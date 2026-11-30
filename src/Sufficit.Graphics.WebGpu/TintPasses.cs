using System.Numerics;
using static Sufficit.Graphics.WebGpu.PacketWords;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Transmissive shadows: per shadow pass, the transmissive casters drawn into a colour tint layer, the table that maps
/// shadow pass slots to tint layers, and the packet section that carries both.
/// </summary>
internal sealed class TintPasses(DrawBatcher batcher)
{
    /// <summary>
    /// Words per shadow pass in the tint section (tint draws, tint layer, opaque map 0 cascades, 1 spot, 2 point, and the
    /// layer in that map), words of the tint table (shadow pass slot to tint layer + 1, the map size in the last word).
    /// </summary>
    internal const int PassWords = 4, TableWords = 64, SizeWord = TableWords - 1;

    /// <summary>First tint table slot of the spot passes and of the point-light faces (cascade c uses slot c).</summary>
    internal const int SpotSlot = CascadeShadows.MaxCascades, PointSlot = CascadeShadows.MaxCascades + SpotShadowPlanner.MaxSpotShadows;

    private readonly List<uint> _passes = [], _draws = [];
    private readonly uint[] _table = new uint[TableWords];

    /// <summary>Shadow passes with transmissive casters this frame (0: no tint section).</summary>
    internal int Layers { get; private set; }

    /// <summary>Tint draws this frame (shadow draw size each).</summary>
    internal int Draws => Layers > 0 ? _draws.Count / FrameBuilder.ShadowDrawWords : 0;

    /// <summary>Tint layer size in texels: a multiple of 64 (rows of the buffer copy are 256-byte aligned), 64 to 2048.</summary>
    internal static uint Size(SceneLighting lighting) => (uint)(Math.Clamp(lighting.TransmissiveShadowMapSize, 64, 2048) + 63) / 64 * 64;

    /// <summary>Starts a frame: no pass has a tint layer yet.</summary>
    internal void Begin(SceneLighting lighting)
    {
        _passes.Clear();
        _draws.Clear();
        Array.Clear(_table);
        Layers = 0;
        _table[SizeWord] = Size(lighting);
    }

    /// <summary>
    /// Records shadow pass <paramref name="slot"/>'s transmissive casters (culled by its frustum, batched by material and
    /// mesh) and gives the pass a tint layer when it has any. map: 0 cascades, 1 spot lights, 2 point-light faces.
    /// </summary>
    internal void AddPass(List<DrawItem> items, Matrix4x4 matrix, PointShadow? point, uint map, int mapLayer, int slot, bool enabled,
        List<uint> instances)
    {
        var count = 0u;
        if (enabled)
        {
            var frustum = Frustum.FromMatrix(matrix);
            var casters = batcher.Scratch();
            foreach (var item in items)
                if (item.Primitive.Material?.TransmissionFactor > 0 && item.Solid && frustum.Intersects(item.Bounds)
                    && (point is null || !PointShadowPlanner.IsFixture(item, point)))
                    casters.Add(item);
            casters.Sort(static (a, b) => a.Material != b.Material ? a.Material - b.Material : a.Mesh - b.Mesh);
            var before = _draws.Count;
            foreach (var (start, run) in batcher.Runs(casters, static (a, b) => a.Material == b.Material && a.Mesh == b.Mesh))
                AddDraw(_draws, 0, (uint)casters[start].Mesh, (uint)casters[start].Material, DrawBatcher.AddInstances(casters, start, run, instances), (uint)run);
            count = (uint)((_draws.Count - before) / FrameBuilder.ShadowDrawWords);
        }
        var layer = count > 0 ? Layers++ : 0;
        if (count > 0) _table[slot] = (uint)layer + 1;
        _passes.Add(count);
        _passes.Add((uint)layer);
        _passes.Add(map);
        _passes.Add((uint)mapLayer);
    }

    /// <summary>Tint draws and tint layer of shadow pass <paramref name="pass"/> this frame.</summary>
    internal (uint Draws, uint Layer) Pass(int pass) => (_passes[pass * PassWords], _passes[pass * PassWords + 1]);

    /// <summary>Words of the tint section: per-pass entries and the table when a pass has transmissive casters, then the tint draws.</summary>
    internal int Words => Layers > 0 ? _passes.Count + TableWords + _draws.Count : 0;

    /// <summary>Writes the tint section (last in the packet); returns the new offset.</summary>
    internal int Write(Span<float> words, int offset)
    {
        if (Layers == 0) return offset;
        offset = Copy(_passes, words, offset);
        foreach (var value in _table) words[offset++] = BitConverter.UInt32BitsToSingle(value);
        return Copy(_draws, words, offset);
    }
}
