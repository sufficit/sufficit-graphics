// Ported from Draco (https://github.com/google/draco), Copyright The Draco Authors, Apache-2.0. See NOTICE.
using System.Buffers.Binary;

namespace Sufficit.Graphics.Formats.Gltf.Draco;

/// <summary>
/// Little-endian reader over a byte array with Draco's bit mode. Copies (<see cref="Clone"/>) share the bytes and keep
/// their own position, which is how the reference decoder hands buffers between stages.
/// </summary>
internal sealed class DecoderBuffer
{
    private readonly byte[] _data;
    private readonly int _end;
    private int _bitStart;
    private long _bitOffset;
    private int _bitEnd;

    public DecoderBuffer(byte[] data, int start, int length)
    {
        _data = data;
        Position = start;
        _end = start + length;
    }

    /// <summary>Absolute position of the next byte.</summary>
    public int Position { get; set; }

    public int Remaining => _end - Position;

    public byte[] Data => _data;

    public DecoderBuffer Clone() => (DecoderBuffer)MemberwiseClone();

    private int Take(int count)
    {
        if (count < 0 || count > Remaining) throw new DracoException("Unexpected end of the Draco buffer.");
        var at = Position;
        Position += count;
        return at;
    }

    public void Advance(long count)
    {
        if (count < 0 || count > Remaining) throw new DracoException("Unexpected end of the Draco buffer.");
        Position += (int)count;
    }

    public byte ReadByte() => _data[Take(1)];

    public sbyte ReadSByte() => (sbyte)_data[Take(1)];

    public ushort ReadUInt16() => BinaryPrimitives.ReadUInt16LittleEndian(_data.AsSpan(Take(2)));

    public int ReadInt32() => BinaryPrimitives.ReadInt32LittleEndian(_data.AsSpan(Take(4)));

    public uint ReadUInt32() => BinaryPrimitives.ReadUInt32LittleEndian(_data.AsSpan(Take(4)));

    public float ReadSingle() => BinaryPrimitives.ReadSingleLittleEndian(_data.AsSpan(Take(4)));

    public ReadOnlySpan<byte> ReadBytes(int count) => _data.AsSpan(Take(count), count);

    /// <summary>Unsigned LEB128 varint limited to 32 bits (at most 5 bytes).</summary>
    public uint ReadVarUInt32()
    {
        var value = ReadVarUInt64(5);
        if (value > uint.MaxValue) throw new DracoException("Varint exceeds 32 bits.");
        return (uint)value;
    }

    /// <summary>Unsigned LEB128 varint limited to 64 bits (at most 10 bytes).</summary>
    public ulong ReadVarUInt64(int maxBytes = 10)
    {
        ulong value = 0;
        for (var i = 0; i < maxBytes; i++)
        {
            var b = ReadByte();
            value |= (ulong)(b & 0x7F) << (7 * i);
            if ((b & 0x80) == 0) return value;
        }
        throw new DracoException("Malformed varint.");
    }

    /// <summary>Starts bit decoding at the current position; with <paramref name="decodeSize"/> a varint size comes first.</summary>
    public ulong StartBitDecoding(bool decodeSize)
    {
        ulong size = 0;
        if (decodeSize) size = ReadVarUInt64();
        _bitStart = Position;
        _bitEnd = _end;
        _bitOffset = 0;
        return size;
    }

    /// <summary>Reads <paramref name="count"/> bits, least significant first; bits past the end read as zero.</summary>
    public uint ReadBits(int count)
    {
        uint value = 0;
        for (var bit = 0; bit < count; bit++)
        {
            var byteOffset = _bitStart + (int)(_bitOffset >> 3);
            if (byteOffset >= _bitEnd) continue;
            value |= (uint)((_data[byteOffset] >> (int)(_bitOffset & 7)) & 1) << bit;
            _bitOffset++;
        }
        return value;
    }

    /// <summary>Ends bit decoding and skips the whole bytes that were consumed.</summary>
    public void EndBitDecoding() => Position = _bitStart + (int)((_bitOffset + 7) / 8);
}
