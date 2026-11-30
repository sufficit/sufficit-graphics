using System.Numerics;
using System.Runtime.InteropServices;

namespace Sufficit.Graphics.WebGpu;

/// <summary>Word-level encoding shared by every section of the frame packet: unsigned words, matrices, vectors and draws.</summary>
internal static class PacketWords
{
    /// <summary>Stores unsigned values as the bits of consecutive float words.</summary>
    internal static void SetWords(Span<float> words, int offset, params ReadOnlySpan<uint> values)
    {
        for (var i = 0; i < values.Length; i++) words[offset + i] = BitConverter.UInt32BitsToSingle(values[i]);
    }

    /// <summary>
    /// Writes a matrix as 16 words. Row-vector Matrix4x4 memory uploaded as-is reads as its transpose in WGSL, so `M * v`
    /// equals `v * M`.
    /// </summary>
    internal static void Write(Span<float> d, Matrix4x4 m) => MemoryMarshal.Cast<Matrix4x4, float>(MemoryMarshal.CreateReadOnlySpan(ref m, 1)).CopyTo(d);

    /// <summary>Writes a vector as four words at <paramref name="offset"/>.</summary>
    internal static void Set(Span<float> d, int offset, Vector4 v) => (d[offset], d[offset + 1], d[offset + 2], d[offset + 3]) = (v.X, v.Y, v.Z, v.W);

    /// <summary>Appends one draw (pipeline or shadow kind, mesh, material, first instance, instance count).</summary>
    internal static void AddDraw(List<uint> list, uint a, uint b, uint c, uint first, uint count)
    {
        list.Add(a); list.Add(b); list.Add(c); list.Add(first); list.Add(count);
    }

    /// <summary>Copies unsigned words to the packet as float bits; returns the offset after them.</summary>
    internal static int Copy(List<uint> values, Span<float> words, int offset)
    {
        foreach (var value in values) words[offset++] = BitConverter.UInt32BitsToSingle(value);
        return offset;
    }
}
