using System.Numerics;
using System.Runtime.InteropServices;

namespace Sufficit.Graphics.WebGpu;

internal sealed partial class FrameBuilder
{
    private static void AddMatrix(List<float> list, Matrix4x4 m)
    {
        Span<float> tmp = stackalloc float[16];
        Write(tmp, m);
        foreach (var f in tmp) list.Add(f);
    }

    private static void AddWords(List<float> list, params ReadOnlySpan<uint> values)
    {
        foreach (var v in values) list.Add(BitConverter.UInt32BitsToSingle(v));
    }

    private static void SetWords(float[] words, int offset, params ReadOnlySpan<uint> values) => SetWords(words.AsSpan(), offset, values);

    private static void SetWords(Span<float> words, int offset, params ReadOnlySpan<uint> values)
    {
        for (var i = 0; i < values.Length; i++) words[offset + i] = BitConverter.UInt32BitsToSingle(values[i]);
    }

    // Row-vector Matrix4x4 memory uploaded as-is reads as its transpose in WGSL, so `M * v` equals `v * M`.
    private static void Write(Span<float> d, Matrix4x4 m) => MemoryMarshal.Cast<Matrix4x4, float>(MemoryMarshal.CreateReadOnlySpan(ref m, 1)).CopyTo(d);

    private static void Set(Span<float> d, int offset, Vector4 v) => (d[offset], d[offset + 1], d[offset + 2], d[offset + 3]) = (v.X, v.Y, v.Z, v.W);
}
