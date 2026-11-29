// Ported from Draco (https://github.com/google/draco), Copyright The Draco Authors, Apache-2.0. See NOTICE.
namespace Sufficit.Graphics.Formats.Gltf.Draco;

/// <summary>Binary rANS decoder with a fixed probability of zero (Draco <c>RAnsBitDecoder</c>, <c>rabs_desc_read</c>).</summary>
internal sealed class RAnsBitDecoder
{
    private const uint LowerBound = 4096, IoBase = 256, Precision = 256;
    private byte _probabilityZero;
    private byte[] _data = [];
    private int _base;
    private int _offset;
    private uint _state;

    public void Start(DecoderBuffer buffer)
    {
        _probabilityZero = buffer.ReadByte();
        var size = buffer.ReadVarUInt32();
        if (size > (uint)buffer.Remaining) throw new DracoException("Bit decoder data exceeds the buffer.");
        var offset = (int)size;
        _data = buffer.Data;
        _base = buffer.Position;
        buffer.Advance(offset);
        if (offset < 1) throw new DracoException("Empty bit decoder data.");
        var last = _data[_base + offset - 1];
        switch (last >> 6)
        {
            case 0:
                _offset = offset - 1;
                _state = last & 0x3Fu;
                break;
            case 1:
                if (offset < 2) throw new DracoException("Truncated bit decoder state.");
                _offset = offset - 2;
                _state = (_data[_base + offset - 2] | (uint)_data[_base + offset - 1] << 8) & 0x3FFFu;
                break;
            case 2:
                if (offset < 3) throw new DracoException("Truncated bit decoder state.");
                _offset = offset - 3;
                _state = (_data[_base + offset - 3] | (uint)_data[_base + offset - 2] << 8 | (uint)_data[_base + offset - 1] << 16) & 0x3FFFFFu;
                break;
            default:
                throw new DracoException("Invalid bit decoder state.");
        }
        _state += LowerBound;
        if (_state >= LowerBound * IoBase) throw new DracoException("Invalid bit decoder state.");
    }

    public bool ReadBit()
    {
        var p = Precision - _probabilityZero;
        if (_state < LowerBound && _offset > 0) _state = _state * IoBase + _data[_base + --_offset];
        var x = _state;
        var quotient = x / Precision;
        var remainder = x % Precision;
        var xn = quotient * p;
        var bit = remainder < p;
        _state = bit ? xn + remainder : x - xn - p;
        return bit;
    }
}
