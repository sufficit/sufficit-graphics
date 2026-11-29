using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace Sufficit.Graphics.Formats.Gltf;

public static partial class MeshoptDecoder
{
    /// <summary>
    /// Octahedral filter, in place: each element holds x and y of a unit vector in octahedral form, the value that
    /// represents 1.0 and a fourth component passed through; the result is the normalised vector as signed normalised
    /// integers.
    /// </summary>
    /// <param name="data">Decoded attribute bytes.</param>
    /// <param name="count">Number of elements.</param>
    /// <param name="stride">4 (8-bit components) or 8 (16-bit components).</param>
    public static void FilterOctahedral(Span<byte> data, int count, int stride)
    {
        if (stride is not (4 or 8)) throw new GltfException($"Meshopt octahedral filter needs a stride of 4 or 8, not {stride}.");
        if (data.Length < (long)count * stride) throw new GltfException("Meshopt filter input is smaller than count * stride.");
        var wide = stride == 8;
        var max = wide ? 32767f : 127f;
        var bytes = MemoryMarshal.Cast<byte, sbyte>(data);
        var words = MemoryMarshal.Cast<byte, short>(data);
        for (var i = 0; i < count; i++)
        {
            var o = i * 4;
            float one = wide ? words[o + 2] : bytes[o + 2];
            float x = (wide ? words[o] : bytes[o]) / one, y = (wide ? words[o + 1] : bytes[o + 1]) / one;
            var z = 1 - MathF.Abs(x) - MathF.Abs(y);
            // Fold the lower hemisphere back.
            var t = MathF.Min(z, 0);
            x -= MathF.CopySign(t, x);
            y -= MathF.CopySign(t, y);
            var scale = max / MathF.Sqrt(x * x + y * y + z * z);
            if (wide) (words[o], words[o + 1], words[o + 2]) = ((short)Round(x * scale), (short)Round(y * scale), (short)Round(z * scale));
            else (bytes[o], bytes[o + 1], bytes[o + 2]) = ((sbyte)Round(x * scale), (sbyte)Round(y * scale), (sbyte)Round(z * scale));
        }
    }

    /// <summary>
    /// Quaternion filter, in place: each 8-byte element holds the three smaller components scaled by √2, and the value of
    /// 1.0 whose two low bits name the omitted (largest, positive) component; the result is the unit quaternion as four
    /// signed normalised 16-bit integers.
    /// </summary>
    /// <param name="data">Decoded attribute bytes.</param>
    /// <param name="count">Number of elements.</param>
    /// <param name="stride">Must be 8.</param>
    public static void FilterQuaternion(Span<byte> data, int count, int stride)
    {
        if (stride != 8) throw new GltfException($"Meshopt quaternion filter needs a stride of 8, not {stride}.");
        if (data.Length < (long)count * stride) throw new GltfException("Meshopt filter input is smaller than count * stride.");
        var words = MemoryMarshal.Cast<byte, short>(data);
        const float Range = 0.70710678f;
        for (var i = 0; i < count; i++)
        {
            var o = i * 4;
            float one = words[o + 3] | 3;
            float x = words[o] / one * Range, y = words[o + 1] / one * Range, z = words[o + 2] / one * Range;
            var w = MathF.Sqrt(MathF.Max(0, 1 - x * x - y * y - z * z));
            var largest = words[o + 3] & 3;
            // The stored components follow the omitted one cyclically.
            words[o + (largest + 1 & 3)] = (short)Round(x * 32767);
            words[o + (largest + 2 & 3)] = (short)Round(y * 32767);
            words[o + (largest + 3 & 3)] = (short)Round(z * 32767);
            words[o + largest] = (short)Round(w * 32767);
        }
    }

    /// <summary>
    /// Exponential filter, in place: each 32-bit value holds a signed 8-bit exponent and a signed 24-bit mantissa and
    /// becomes the float <c>2^e * m</c>.
    /// </summary>
    /// <param name="data">Decoded attribute bytes.</param>
    /// <param name="count">Number of elements.</param>
    /// <param name="stride">A multiple of 4.</param>
    public static void FilterExponential(Span<byte> data, int count, int stride)
    {
        if (stride <= 0 || stride % 4 != 0) throw new GltfException($"Meshopt exponential filter needs a stride that is a multiple of 4, not {stride}.");
        if (data.Length < (long)count * stride) throw new GltfException("Meshopt filter input is smaller than count * stride.");
        for (var o = 0; o < count * stride; o += 4)
        {
            var v = BinaryPrimitives.ReadInt32LittleEndian(data[o..]);
            BinaryPrimitives.WriteSingleLittleEndian(data[o..], MathF.ScaleB((v << 8) >> 8, v >> 24));
        }
    }

    // Round half away from zero, as the reference decoder does.
    private static int Round(float value) => (int)(value + (value >= 0 ? .5f : -.5f));
}
