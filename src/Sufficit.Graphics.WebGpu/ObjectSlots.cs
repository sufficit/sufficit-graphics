using System.Runtime.CompilerServices;
using static Sufficit.Graphics.WebGpu.PacketWords;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Persistent object slots mirrored on the GPU. Each (node, primitive, instance) or water surface keeps its slot for the
/// builder's lifetime; only entries whose content changed are sent, as contiguous runs.
/// </summary>
internal sealed class ObjectSlots
{
    private readonly Dictionary<ObjectSlotKey, int> _ids = [];
    private readonly Stack<int> _free = new();
    private int[] _stamp = new int[64];
    private int _frame = 1;
    private readonly List<(int Start, int Count)> _runs = [];
    private float[] _data = new float[FrameBuilder.ObjectWords * 64];
    private bool[] _dirty = new bool[64];

    internal int Count { get; private set; }

    /// <summary>GPU buffer size in slots: a power of two, so growth is rare and both sides agree on it.</summary>
    internal int Capacity { get; private set; } = 64;

    /// <summary>True when the capacity grew since the last <see cref="TakeDirtyRuns"/> (the GPU buffer is recreated).</summary>
    internal bool Grew { get; private set; }

    /// <summary>
    /// Slot of an owner (a node or a water surface) and, for nodes, one of its primitives and the instance (-1 for a
    /// node without <see cref="Node.Instances"/>).
    /// </summary>
    internal int Slot(object owner, object? part = null, int instance = -1)
    {
        var key = new ObjectSlotKey(owner, part, instance);
        if (_ids.TryGetValue(key, out var slot))
        {
            _stamp[slot] = _frame;
            return slot;
        }
        slot = _free.Count > 0 ? _free.Pop() : Count++;
        _ids[key] = slot;
        if (Count > Capacity)
        {
            Capacity *= 2;
            Array.Resize(ref _data, Capacity * FrameBuilder.ObjectWords);
            Array.Resize(ref _dirty, Capacity);
            Array.Resize(ref _stamp, Capacity);
            Grew = true;
        }
        _dirty[slot] = true;
        _stamp[slot] = _frame;
        return slot;
    }

    /// <summary>Marks a slot its owner already holds as asked for in this frame, as <see cref="Slot"/> does without the lookup.</summary>
    internal void Keep(int slot) => _stamp[slot] = _frame;

    /// <summary>Stores an entry, marking the slot dirty only when its content changed.</summary>
    internal void Set(int slot, ReadOnlySpan<float> entry)
    {
        var target = _data.AsSpan(slot * FrameBuilder.ObjectWords, FrameBuilder.ObjectWords);
        if (!_dirty[slot] && target.SequenceEqual(entry)) return;
        entry.CopyTo(target);
        _dirty[slot] = true;
    }

    /// <summary>Ends the frame: slots asked for from now on belong to the next one.</summary>
    internal void NextFrame() => _frame++;

    /// <summary>Frees the slots nobody asked for in the current frame, so later keys reuse them.</summary>
    internal void Sweep()
    {
        List<ObjectSlotKey>? gone = null;
        foreach (var (key, slot) in _ids)
            if (_stamp[slot] != _frame) (gone ??= []).Add(key);
        if (gone is null) return;
        foreach (var key in gone)
        {
            _free.Push(_ids[key]);
            _ids.Remove(key);
        }
    }

    /// <summary>True when slot <paramref name="slot"/>'s entry changed since the last <see cref="TakeDirtyRuns"/>.</summary>
    internal bool IsDirty(int slot) => slot < Count && _dirty[slot];

    internal void MarkAll() => Array.Fill(_dirty, true, 0, Count);

    /// <summary>Dirty slots as (start, count) runs, clearing the flags. The list is reused by the next call.</summary>
    internal List<(int Start, int Count)> TakeDirtyRuns()
    {
        if (Grew) MarkAll();
        Grew = false;
        var runs = _runs;
        runs.Clear();
        for (var i = 0; i < Count;)
        {
            if (!_dirty[i]) { i++; continue; }
            var start = i;
            while (i < Count && _dirty[i]) _dirty[i++] = false;
            runs.Add((start, i - start));
        }
        return runs;
    }

    internal ReadOnlySpan<float> Entries(int start, int count) => _data.AsSpan(start * FrameBuilder.ObjectWords, count * FrameBuilder.ObjectWords);

    /// <summary>
    /// Builds every item's entry in its persistent slot; morph weights are appended to <paramref name="weights"/> in item
    /// order (stable offsets).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal void WriteItems(List<DrawItem> items, List<float> weights, GpuResources resources)
    {
        Span<float> entry = stackalloc float[FrameBuilder.ObjectWords];
        foreach (var item in items)
        {
            var press = item.Primitive.Material?.PressResponse ?? 0;
            var cover = PackCover(item.Primitive.Material);
            // A rigid part whose node did not move and whose wind did not change has the same entry as last frame:
            // skip it instead of rebuilding and comparing its 44 words (most of a large static scene, every frame).
            if (item.Written && !item.Skinned && item.MorphOffset < 0 && !item.Moved && item.Wind == item.WrittenWind && press == item.WrittenPress && cover == item.WrittenCover) continue;
            (item.Written, item.WrittenWind, item.WrittenPress, item.WrittenCover) = (true, item.Wind, press, cover);
            var morphOffset = item.MorphOffset;
            var targets = morphOffset >= 0 ? item.Primitive.Targets.Count : 0;
            var nodeWeights = item.Node.MorphWeights ?? item.Node.Mesh!.MorphWeights;
            var weightOffset = (uint)weights.Count;
            for (var t = 0; t < targets; t++) weights.Add(t < nodeWeights.Length ? nodeWeights[t] : 0);
            entry.Clear();
            Write(entry[..16], item.Model);
            Write(entry.Slice(16, 16), item.Normal);
            SetWords(entry, 32, item.JointOffset, item.Skinned ? 1u : 0u, (uint)Math.Max(0, morphOffset), (uint)targets,
                (uint)(morphOffset >= 0 ? resources.MorphVertices(item.Primitive) : item.Primitive.VertexCount), weightOffset, BitConverter.SingleToUInt32Bits(press), cover);
            (entry[40], entry[41], entry[42], entry[43]) = (item.Wind.X, item.Wind.Y, item.Wind.Z, item.Wind.W);
            Set(item.Slot, entry);
        }
    }

    /// <summary>
    /// Ground cover range (low half) and depth (high half) as WGSL <c>unpack2x16float</c> reads them; 0 when off.
    /// An inner range replaces the depth, negated. A start replaces both and negates the range.
    /// </summary>
    internal static uint PackCover(Assets.Material? material)
    {
        if (material is not { GroundCoverRange: > 0 }) return 0;
        if (material.GroundCoverStart > 0)
            return BitConverter.HalfToUInt16Bits((Half)(-material.GroundCoverRange)) | (uint)BitConverter.HalfToUInt16Bits((Half)material.GroundCoverStart) << 16;
        var second = material.GroundCoverInnerRange > 0 ? -material.GroundCoverInnerRange : Math.Max(0, material.GroundCoverDepth);
        return second == 0 ? 0 : BitConverter.HalfToUInt16Bits((Half)material.GroundCoverRange) | (uint)BitConverter.HalfToUInt16Bits((Half)second) << 16;
    }
}
