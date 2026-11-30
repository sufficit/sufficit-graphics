using System.Numerics;

namespace Sufficit.Graphics.WebGpu;

internal sealed partial class FrameBuilder
{
    /// <summary>
    /// Transmissive shadows: words per shadow pass in the tint section (tint draws, tint layer, opaque map 0 cascades,
    /// 1 spot, 2 point, and the layer in that map), words of the tint table (shadow pass slot to tint layer + 1, the map
    /// size in the last word) and the colour format of the tint layers (the executors copy its texels into a buffer that
    /// the scene shader unpacks as rgba8).
    /// </summary>
    internal const int TintPassWords = 4, TintTableWords = 64, TintSizeWord = TintTableWords - 1;

    /// <summary>First tint table slot of the spot passes and of the point-light faces (cascade c uses slot c).</summary>
    internal const int TintSpotSlot = MaxCascades, TintPointSlot = MaxCascades + MaxSpotShadows;

    /// <inheritdoc cref="TintPassWords" />
    internal const string TintShadowFormat = "rgba8unorm";

    private readonly List<uint> _tintPasses = [], _tintDraws = [];
    private readonly uint[] _tintTable = new uint[TintTableWords];
    private int _tintLayers;

    // Tint layer size in texels: a multiple of 64 (rows of the buffer copy are 256-byte aligned), 64 to 2048.
    private static uint TintSize(SceneLighting lighting) => (uint)(Math.Clamp(lighting.TransmissiveShadowMapSize, 64, 2048) + 63) / 64 * 64;

    private void BeginTint(SceneLighting lighting)
    {
        _tintPasses.Clear();
        _tintDraws.Clear();
        Array.Clear(_tintTable);
        _tintLayers = 0;
        _tintTable[TintSizeWord] = TintSize(lighting);
    }

    // Records shadow pass `pass`'s transmissive casters (culled by its frustum, batched by material and mesh) and gives the
    // pass a tint layer when it has any. map: 0 cascades, 1 spot lights, 2 point-light faces; slot: its tint table slot.
    private void AddTintPass(List<Item> items, Matrix4x4 matrix, PointShadow? point, uint map, int mapLayer, int slot, bool enabled,
        List<uint> instances)
    {
        var count = 0u;
        if (enabled)
        {
            var frustum = Frustum.FromMatrix(matrix);
            var casters = _sorted;
            casters.Clear();
            foreach (var item in items)
                if (item.Primitive.Material?.TransmissionFactor > 0 && CastsShadow(item.Node, item.Primitive) && frustum.Intersects(item.Bounds)
                    && (point is null || !IsFixture(item, point)))
                    casters.Add(item);
            casters.Sort(static (a, b) => a.Material != b.Material ? a.Material - b.Material : a.Mesh - b.Mesh);
            var before = _tintDraws.Count;
            foreach (var (start, run) in Runs(casters, static (a, b) => a.Material == b.Material && a.Mesh == b.Mesh))
                AddDraw(_tintDraws, 0, (uint)casters[start].Mesh, (uint)casters[start].Material, AddInstances(casters, start, run, instances), (uint)run);
            count = (uint)((_tintDraws.Count - before) / ShadowDrawWords);
        }
        var layer = count > 0 ? _tintLayers++ : 0;
        if (count > 0) _tintTable[slot] = (uint)layer + 1;
        _tintPasses.Add(count);
        _tintPasses.Add((uint)layer);
        _tintPasses.Add(map);
        _tintPasses.Add((uint)mapLayer);
    }

    // Words of the tint section: per-pass entries and the table when a pass has transmissive casters, then the tint draws.
    private int TintWords => _tintLayers > 0 ? _tintPasses.Count + TintTableWords + _tintDraws.Count : 0;

    // Writes the tint section (last in the packet); returns the new offset.
    private int WriteTint(Span<float> words, int offset)
    {
        if (_tintLayers == 0) return offset;
        foreach (var value in _tintPasses) words[offset++] = BitConverter.UInt32BitsToSingle(value);
        foreach (var value in _tintTable) words[offset++] = BitConverter.UInt32BitsToSingle(value);
        foreach (var value in _tintDraws) words[offset++] = BitConverter.UInt32BitsToSingle(value);
        return offset;
    }
}
