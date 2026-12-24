using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Shadow map caching (C25): a shadow map layer keeps what the last pass drew into it, so a pass whose light projection and
/// casters are exactly those of the pass that last drew that layer, with none of those casters changed since, need not
/// run again. Each layer (cascade c, spot slot s, point face f) remembers the signature of its last pass: the projection's
/// bits and, per shadow draw, the pipeline, mesh, material and the object slots of its instances. A caster changed when its
/// object entry changed this frame (moved, new instance transform, new slot), when it is skinned or morphed and any joint
/// or morph weight changed, or when it sways in a wind that blows (or blew last frame). Everything else that could change a
/// map invalidates every layer: a structure change or a material edit beyond the shading factors, found by <see cref="FrameBuilder.Sync"/>, a packet that
/// resends everything (the executor lost state, a capture starts), and a shadow array the executor allocates again.
/// Conservative by design: a pass is reused only when it would draw the same thing.
/// </summary>
internal sealed class ShadowCache
{
    /// <summary>Layers tracked: every cascade, spot slot and point-light face.</summary>
    internal const int Layers = CascadeShadows.MaxCascades + SpotShadowPlanner.MaxSpotShadows + PointShadowPlanner.MaxPointShadows * 6;

    /// <summary>First layer key of the spot slots and of the point-light faces (cascade c is key c).</summary>
    internal const int SpotKey = CascadeShadows.MaxCascades, PointKey = CascadeShadows.MaxCascades + SpotShadowPlanner.MaxSpotShadows;

    private readonly List<uint>[] _signatures = new List<uint>[Layers];
    private readonly bool[] _valid = new bool[Layers];
    private List<uint> _scratch = [];
    private bool[] _changed = new bool[64];
    private readonly List<Matrix4x4> _joints = [];
    private readonly List<Effects.GroundPress> _presses = [];
    private readonly List<float> _weights = [];
    private Vector3 _coverCenter;
    private bool _posesChanged, _windy, _wasWindy, _gpuChanged;
    // Cascades redrawn less often than every frame (C32): the projection and texel size each layer was drawn with, whether
    // it has skipped a change since, and the frame counter that staggers the redraws.
    private readonly Matrix4x4[] _matrices = new Matrix4x4[Layers];
    private readonly float[] _texels = new float[Layers];
    private readonly bool[] _pending = new bool[Layers];
    private long _frame;
    private (int Layers, int Size) _cascades, _spots, _points;

    internal ShadowCache()
    {
        for (var i = 0; i < Layers; i++) _signatures[i] = [];
    }

    /// <summary>Reuse layers at all (<see cref="SceneLighting.ShadowMapCaching"/>); when off, every pass runs.</summary>
    internal bool Enabled { get; private set; } = true;

    /// <summary>Forgets every layer: the next pass of each runs.</summary>
    internal void Invalidate() => Array.Clear(_valid);

    /// <summary>
    /// Starts a frame: which object slots changed (from <paramref name="slots"/>' dirty flags, before they are taken), whether
    /// any joint or morph weight changed since the last frame, and whether the wind moves swaying casters.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal void Begin(bool enabled, List<DrawItem> items, ObjectSlots slots, List<Matrix4x4> joints, List<float> weights, float windSpeed,
        List<Effects.GroundPress>? presses = null, Vector3 coverCenter = default)
    {
        if (!enabled && Enabled) Invalidate();
        Enabled = enabled;
        _frame++;
        if (!enabled) return;
        if (_changed.Length < slots.Capacity) _changed = new bool[slots.Capacity];
        else Array.Clear(_changed);
        _posesChanged = Changed(joints, _joints) | Changed(weights, _weights);
        (_wasWindy, _windy) = (_windy, windSpeed > 0);
        var windy = _windy || _wasWindy;
        var pressed = presses is null ? _presses.Count > 0 : !presses.SequenceEqual(_presses);
        if (pressed)
        {
            _presses.Clear();
            if (presses is not null) _presses.AddRange(presses);
        }
        var recentred = coverCenter != _coverCenter;
        _coverCenter = coverCenter;
        foreach (var item in items)
        {
            var wind = item.Wind;
            _changed[item.Slot] = slots.IsDirty(item.Slot) || (_posesChanged && (item.Skinned || item.MorphOffset >= 0))
                || (windy && (wind.X > 0 || wind.W > 0))
                || (pressed && item.Primitive.Material is { PressResponse: > 0 })
                || (recentred && item.Primitive.Material is { GroundCoverRange: > 0 });
        }
    }

    /// <summary>
    /// Whether the GPU-culled casters may draw something else this frame (<see cref="GpuInstanceSets.CastersChanged"/>): a
    /// layer with an indirect shadow draw is then drawn again.
    /// </summary>
    internal void GpuCasters(bool changed) => _gpuChanged = changed;

    /// <summary>
    /// Compares the shadow arrays the executor holds this frame with last frame's: an array allocated again (another layer
    /// count or size, or released and allocated) holds nothing, so its layers are forgotten.
    /// </summary>
    internal void Targets(ShadowResidency residency)
    {
        Check(ref _cascades, residency.Cascades, 0, CascadeShadows.MaxCascades);
        Check(ref _spots, residency.Spots, SpotKey, SpotShadowPlanner.MaxSpotShadows);
        Check(ref _points, residency.Points, PointKey, PointShadowPlanner.MaxPointShadows * 6);
    }

    /// <summary>
    /// True when layer <paramref name="key"/> already holds what this pass would draw: its projection and the shadow draws
    /// from <paramref name="firstDraw"/> (with their instances) equal the signature of the pass that last drew it, and none
    /// of those casters changed. Otherwise the layer remembers this pass, which must run.
    /// </summary>
    internal bool Reuse(int key, Matrix4x4 matrix, List<uint> draws, int firstDraw, List<uint> instances) =>
        Resolve(key, matrix, 0, draws, firstDraw, instances, 1, default, 0) == ShadowLayerState.Same;

    /// <summary>The projection layer <paramref name="key"/> was last drawn with, and its texel size in metres (cascades).</summary>
    internal (Matrix4x4 Matrix, float Texel) Drawn(int key) => (_matrices[key], _texels[key]);

    /// <summary>
    /// As <see cref="Reuse"/>, for a cascade that may be redrawn every <paramref name="interval"/> frames (C32): when the
    /// layer differs from this pass but it is not this layer's frame, and the projection it was drawn with still covers the
    /// view slice (the sphere at <paramref name="center"/> with <paramref name="radius"/>), the answer is
    /// <see cref="ShadowLayerState.Stale"/>: the pass does not run and the frame uses <see cref="Drawn"/>. The layer then
    /// owes a redraw, which it gets on its next frame even if nothing changes any more. Layers take turns: layer
    /// <paramref name="key"/> is due when (frame + key) is a multiple of its interval.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal ShadowLayerState Resolve(int key, Matrix4x4 matrix, float texel, List<uint> draws, int firstDraw, List<uint> instances, int interval,
        Vector3 center, float radius)
    {
        if (!Enabled) return ShadowLayerState.Draw;
        var signature = _scratch;
        signature.Clear();
        var m = MemoryMarshal.CreateReadOnlySpan(ref Unsafe.As<Matrix4x4, float>(ref matrix), 16);
        foreach (var value in m) signature.Add(BitConverter.SingleToUInt32Bits(value));
        var changed = false;
        for (var d = firstDraw; d < draws.Count; d += FrameBuilder.ShadowDrawWords)
        {
            // Draw words: pipeline, mesh, material, first instance (an offset that moves between frames), instance count.
            var (first, count) = ((int)draws[d + 3], (int)draws[d + 4]);
            signature.Add(draws[d]); signature.Add(draws[d + 1]); signature.Add(draws[d + 2]); signature.Add((uint)count);
            // An indirect draw (a GPU-culled set): the culling pass decides its instances.
            if (draws[d + 4] == GpuInstanceSets.Indirect)
            {
                signature.Add(draws[d + 3]);
                changed |= _gpuChanged;
                continue;
            }
            for (var i = first; i < first + count; i++)
            {
                var slot = instances[i];
                signature.Add(slot);
                changed |= slot < _changed.Length && _changed[slot];
            }
        }
        var stored = _signatures[key];
        if (_valid[key] && !changed && !_pending[key] && CollectionsMarshal.AsSpan(signature).SequenceEqual(CollectionsMarshal.AsSpan(stored)))
            return ShadowLayerState.Same;
        if (interval > 1 && _valid[key] && (_frame + key) % interval != 0 && Covers(_matrices[key], center, radius))
        {
            _pending[key] = true;
            return ShadowLayerState.Stale;
        }
        (_signatures[key], _scratch) = (signature, stored);
        (_valid[key], _pending[key], _matrices[key], _texels[key]) = (true, false, matrix, texel);
        return ShadowLayerState.Draw;
    }

    /// <summary>
    /// True when the orthographic light projection <paramref name="matrix"/> still holds the sphere: inside its square and
    /// not past its far plane (the near plane is pulled back past every caster).
    /// </summary>
    internal static bool Covers(Matrix4x4 matrix, Vector3 center, float radius)
    {
        // Row-vector matrices: the first and third columns scale world lengths by 1 / half-width and 1 / depth range.
        var across = radius * MathF.Sqrt(matrix.M11 * matrix.M11 + matrix.M21 * matrix.M21 + matrix.M31 * matrix.M31);
        var along = radius * MathF.Sqrt(matrix.M13 * matrix.M13 + matrix.M23 * matrix.M23 + matrix.M33 * matrix.M33);
        var p = Vector3.Transform(center, matrix);
        return MathF.Abs(p.X) + across <= 1 && MathF.Abs(p.Y) + across <= 1 && p.Z + along <= 1 && p.Z - along >= 0;
    }

    // True when the frame's list differs from the copy of the last frame; keeps the new copy.
    private static bool Changed<T>(List<T> current, List<T> previous) where T : unmanaged
    {
        var now = CollectionsMarshal.AsSpan(current);
        var before = CollectionsMarshal.AsSpan(previous);
        if (MemoryMarshal.AsBytes(now).SequenceEqual(MemoryMarshal.AsBytes(before))) return false;
        previous.Clear();
        previous.AddRange(now);
        return true;
    }

    private void Check(ref (int Layers, int Size) last, ShadowTarget target, int first, int count)
    {
        var now = (target.Layers, target.Size);
        if (now == last) return;
        last = now;
        Array.Clear(_valid, first, count);
    }
}
