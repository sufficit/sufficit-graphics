using System.Buffers.Binary;

namespace Sufficit.Graphics.Formats.Gltf;

/// <summary>
/// Decoder for <c>EXT_meshopt_compression</c> in managed code, following the bitstream in the extension specification:
/// attribute streams (mode 0), triangle index streams (mode 1), index sequences (mode 2) and the octahedral,
/// quaternion and exponential filters. Malformed input throws <see cref="GltfException"/>; it never reads or writes
/// outside the given spans.
/// </summary>
public static partial class MeshoptDecoder
{
    private const byte AttributeHeader = 0xa0, TriangleHeader = 0xe1, SequenceHeader = 0xd1;
    private const int AttributeTail = 32, TriangleTail = 16, SequenceTail = 4, GroupSize = 16;

    /// <summary>Decodes an attribute stream (mode <c>ATTRIBUTES</c>) into <paramref name="count"/> elements of <paramref name="stride"/> bytes.</summary>
    /// <param name="source">Compressed bytes of the buffer view.</param>
    /// <param name="count">Number of elements.</param>
    /// <param name="stride">Bytes per element: a multiple of 4, at most 256.</param>
    /// <param name="destination">Receives <c>count * stride</c> bytes.</param>
    public static void DecodeAttributes(ReadOnlySpan<byte> source, int count, int stride, Span<byte> destination)
    {
        if (stride <= 0 || stride > 256 || stride % 4 != 0) throw new GltfException($"Meshopt attribute stride {stride} is not a multiple of 4 up to 256.");
        if (count < 0 || destination.Length < (long)count * stride) throw new GltfException("Meshopt attribute output is smaller than count * stride.");
        var tail = Math.Max(stride, AttributeTail);
        if (source.Length < 1 + tail) throw new GltfException("Meshopt attribute stream is truncated.");
        if (source[0] != AttributeHeader) throw new GltfException($"Meshopt attribute stream has header 0x{source[0]:x2}; only version 0 (0xa0) is supported.");

        // Data blocks live in [1, end); the baseline element is the last `stride` bytes of the stream.
        var end = source.Length - tail;
        Span<byte> last = stackalloc byte[256];
        source.Slice(source.Length - stride, stride).CopyTo(last);
        Span<byte> deltas = stackalloc byte[256];
        var maxBlock = Math.Min(8192 / stride & ~15, 256);
        var position = 1;
        for (var done = 0; done < count;)
        {
            var block = Math.Min(count - done, maxBlock);
            var groups = (block + GroupSize - 1) / GroupSize;
            var headerBytes = (groups + 3) / 4;
            // One data block per byte of the element: two header bits per group of 16, then the groups' deltas.
            for (var k = 0; k < stride; k++)
            {
                if (position + headerBytes > end) throw new GltfException("Meshopt attribute stream is truncated.");
                var header = source.Slice(position, headerBytes);
                position += headerBytes;
                for (var g = 0; g < groups; g++)
                    position = DecodeGroup(source, position, end, header[g / 4] >> g % 4 * 2 & 3, deltas.Slice(g * GroupSize, GroupSize));
                // Zigzag byte deltas against the same byte of the previous element, in wrap-around 8-bit arithmetic.
                var value = last[k];
                for (var i = 0; i < block; i++)
                {
                    var d = deltas[i];
                    value = (byte)(value + ((d & 1) != 0 ? ~(d >> 1) : d >> 1));
                    destination[(done + i) * stride + k] = value;
                }
                last[k] = value;
            }
            done += block;
        }
        if (position != end) throw new GltfException("Meshopt attribute stream has bytes left after the last block.");
    }

    // Reads the 16 deltas of one group and returns the position after it.
    private static int DecodeGroup(ReadOnlySpan<byte> source, int position, int end, int mode, Span<byte> deltas)
    {
        switch (mode)
        {
            case 0:
                deltas.Clear();
                return position;
            case 3:
                if (position + GroupSize > end) throw new GltfException("Meshopt attribute stream is truncated.");
                source.Slice(position, GroupSize).CopyTo(deltas);
                return position + GroupSize;
        }
        // Sentinel encodings: 2 or 4 bits per delta, first delta in the most significant bits; an all-ones value means
        // the real delta follows the packed block as a full byte.
        var bits = mode == 1 ? 2 : 4;
        var packed = GroupSize * bits / 8;
        var sentinel = (1 << bits) - 1;
        var perByte = 8 / bits;
        var extra = position + packed;
        if (extra > end) throw new GltfException("Meshopt attribute stream is truncated.");
        for (var i = 0; i < GroupSize; i++)
        {
            var code = source[position + i / perByte] >> 8 - bits - i % perByte * bits & sentinel;
            if (code != sentinel) { deltas[i] = (byte)code; continue; }
            if (extra >= end) throw new GltfException("Meshopt attribute stream is truncated.");
            deltas[i] = source[extra++];
        }
        return extra;
    }

    /// <summary>Decodes an index sequence (mode <c>INDICES</c>): deltas against two alternating baselines.</summary>
    /// <param name="source">Compressed bytes of the buffer view.</param>
    /// <param name="count">Number of indices.</param>
    /// <param name="indexSize">Bytes per index: 2 or 4.</param>
    /// <param name="destination">Receives <c>count * indexSize</c> bytes, little endian.</param>
    public static void DecodeIndexSequence(ReadOnlySpan<byte> source, int count, int indexSize, Span<byte> destination)
    {
        CheckIndexOutput(count, indexSize, destination);
        if (source.Length < 1 + SequenceTail) throw new GltfException("Meshopt index sequence is truncated.");
        if (source[0] != SequenceHeader) throw new GltfException($"Meshopt index sequence has header 0x{source[0]:x2}; only version 1 (0xd1) is supported.");
        var end = source.Length - SequenceTail;
        var position = 1;
        Span<uint> last = stackalloc uint[2];
        last.Clear();
        for (var i = 0; i < count; i++)
        {
            var v = ReadVarint(source, ref position, end);
            var baseline = (int)(v & 1);
            var d = v >> 1;
            last[baseline] += (d & 1) != 0 ? ~(d >> 1) : d >> 1;
            WriteIndex(destination, i, indexSize, last[baseline]);
        }
        if (position != end) throw new GltfException("Meshopt index sequence has bytes left after the last index.");
    }

    private static void CheckIndexOutput(int count, int indexSize, Span<byte> destination)
    {
        if (indexSize is not (2 or 4)) throw new GltfException($"Meshopt index size {indexSize} is not 2 or 4.");
        if (count < 0 || destination.Length < (long)count * indexSize) throw new GltfException("Meshopt index output is smaller than count * size.");
    }

    // Unsigned LEB128, at most five bytes.
    private static uint ReadVarint(ReadOnlySpan<byte> source, ref int position, int end)
    {
        var result = 0u;
        for (var shift = 0; shift < 35; shift += 7)
        {
            if (position >= end) throw new GltfException("Meshopt index stream is truncated.");
            var b = source[position++];
            result |= (uint)(b & 0x7f) << shift;
            if (b < 0x80) return result;
        }
        throw new GltfException("Meshopt index stream has a malformed integer.");
    }

    private static void WriteIndex(Span<byte> destination, int index, int indexSize, uint value)
    {
        if (indexSize == 2) BinaryPrimitives.WriteUInt16LittleEndian(destination[(index * 2)..], (ushort)value);
        else BinaryPrimitives.WriteUInt32LittleEndian(destination[(index * 4)..], value);
    }
}
