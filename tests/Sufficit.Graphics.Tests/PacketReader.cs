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
