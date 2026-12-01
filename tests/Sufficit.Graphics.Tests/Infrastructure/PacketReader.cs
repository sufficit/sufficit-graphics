using System.Runtime.InteropServices;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

/// <summary>Reads a WebGPU frame packet through its self-describing header, like the JS executor does.</summary>
internal sealed class PacketReader
{
    internal PacketReader(byte[] packet)
    {
        Words = MemoryMarshal.Cast<byte, float>(packet).ToArray();
        // Main and mirror globals, then one 16-word light projection per shadow pass (cascades, spot lights, point-light faces).
        var offset = (int)U(0) + (int)U(6) * (1 + (int)U(15)) + 16 * ShadowPasses;
        for (var r = 0; r < U(17); r++)
        {
            var (start, count) = ((int)U(offset), (int)U(offset + 1));
            for (var i = 0; i < count; i++) Updated[start + i] = offset + 2 + i * FrameBuilder.ObjectWords;
            offset += 2 + count * FrameBuilder.ObjectWords;
        }
        offset += (int)U(3) * 16;
        WeightsOffset = offset;
        offset += (int)U(4);
        Instances = Enumerable.Range(0, (int)U(19)).Select(i => U(offset + i)).ToArray();
        offset += (int)U(19);
        DrawsOffset = offset;
    }

    internal float[] Words { get; }

    /// <summary>First word of the joint matrices (16 words each, header word 3 of them).</summary>
    internal int JointsOffset => WeightsOffset - Header(3) * 16;

    /// <summary>Joint matrix <paramref name="index"/> of the packet.</summary>
    internal System.Numerics.Matrix4x4 Joint(int index)
    {
        var o = JointsOffset + index * 16;
        var w = Words;
        return new(w[o], w[o + 1], w[o + 2], w[o + 3], w[o + 4], w[o + 5], w[o + 6], w[o + 7], w[o + 8], w[o + 9], w[o + 10], w[o + 11],
            w[o + 12], w[o + 13], w[o + 14], w[o + 15]);
    }

    /// <summary>Shadow passes: cascades, spot lights and point-light faces.</summary>
    internal int ShadowPasses => (int)U(21) + (int)U(27) + (int)U(23);

    /// <summary>Start of the per-pass shadow draw counts (the shadow draws follow them).</summary>
    internal int ShadowCountsOffset => DrawsOffset + Header(1) * FrameBuilder.DrawWords;

    /// <summary>Light projection of shadow pass <paramref name="pass"/>, as written (row-vector convention).</summary>
    internal System.Numerics.Matrix4x4 ShadowPassMatrix(int pass)
    {
        var o = (int)U(0) + (int)U(6) * (1 + (int)U(15)) + 16 * pass;
        var w = Words;
        return new(w[o], w[o + 1], w[o + 2], w[o + 3], w[o + 4], w[o + 5], w[o + 6], w[o + 7],
            w[o + 8], w[o + 9], w[o + 10], w[o + 11], w[o + 12], w[o + 13], w[o + 14], w[o + 15]);
    }
    /// <summary>Start of the local light section (after the water blocks): header [30] lights of [31] words.</summary>
    internal int LocalLightsOffset => ShadowCountsOffset + ShadowPasses + Header(5) * FrameBuilder.ShadowDrawWords
        + Header(11) * FrameBuilder.DrawWords + Header(12) * Header(13);

    /// <summary>Offset of local light <paramref name="index"/> (present when the section was sent).</summary>
    internal int LocalLight(int index) => LocalLightsOffset + index * Header(31);

    /// <summary>Start of the cluster section: header [32] words, grid then light lists.</summary>
    internal int ClustersOffset => LocalLightsOffset + Header(30) * Header(31);

    /// <summary>Cluster grid word (list offset &lt;&lt; 8 | count) and the lights it lists.</summary>
    internal (uint Word, uint[] Lights) Cluster(int index)
    {
        var word = U(ClustersOffset + index);
        return (word, Enumerable.Range(0, (int)(word & 255)).Select(k => U(ClustersOffset + (int)(word >> 8) + k)).ToArray());
    }

    /// <summary>Start of the tint section (last; present when header [33] &gt; 0): [36]-word pass entries, the [37]-word table, then [35] draws.</summary>
    internal int TintOffset => ClustersOffset + Header(32);

    /// <summary>Tint entry of shadow pass <paramref name="pass"/>: tint draws, tint layer, opaque map (0 cascades, 1 spot, 2 point), map layer.</summary>
    internal uint[] TintPass(int pass) => Enumerable.Range(0, Header(36)).Select(i => U(TintOffset + pass * Header(36) + i)).ToArray();

    /// <summary>Tint table: shadow pass slot to tint layer + 1 (0: none); the last word is the layer size.</summary>
    internal uint[] TintTable => Enumerable.Range(0, Header(37)).Select(i => U(TintOffset + ShadowPasses * Header(36) + i)).ToArray();

    /// <summary>A field of every tint draw (0 unused, 1 mesh, 2 material, 3 first instance, 4 count), in pass order.</summary>
    internal uint[] TintDraws(int field)
    {
        var start = TintOffset + ShadowPasses * Header(36) + Header(37);
        return Enumerable.Range(0, Header(35)).Select(d => U(start + d * FrameBuilder.ShadowDrawWords + field)).ToArray();
    }

    /// <summary>Start of the pass graph (last): header [39] entries of [40] words.</summary>
    internal int GraphOffset => TintOffset + (Header(33) > 0 ? ShadowPasses * Header(36) + Header(37) + Header(35) * FrameBuilder.ShadowDrawWords : 0);

    /// <summary>Pass graph entries (see <see cref="PassGraph"/> for the words), in submission order.</summary>
    internal uint[][] Passes => Enumerable.Range(0, Header(39))
        .Select(e => Enumerable.Range(0, Header(40)).Select(i => U(GraphOffset + e * Header(40) + i)).ToArray()).ToArray();

    /// <summary>Words described by the header (equals the packet length).</summary>
    internal int Length => GraphOffset + Header(39) * Header(40);

    internal Dictionary<int, int> Updated { get; } = [];
    internal uint[] Instances { get; }
    internal int WeightsOffset { get; }
    internal int DrawsOffset { get; }

    internal uint U(int index) => BitConverter.SingleToUInt32Bits(Words[index]);
    internal int Header(int index) => (int)U(index);

    /// <summary>A field of every main draw (0 pipeline, 1 mesh, 2 material, 3 first instance, 4 count).</summary>
    internal uint[] Draws(int field) => Enumerable.Range(0, Header(1)).Select(d => U(DrawsOffset + d * FrameBuilder.DrawWords + field)).ToArray();

    /// <summary>Slot of the first instance of each main draw.</summary>
    internal uint[] DrawSlots() => Draws(3).Select(first => Instances[first]).ToArray();

    /// <summary>Entry of a slot updated in this packet.</summary>
    internal ReadOnlySpan<float> Entry(int slot) => Words.AsSpan(Updated[slot], FrameBuilder.ObjectWords);
}
