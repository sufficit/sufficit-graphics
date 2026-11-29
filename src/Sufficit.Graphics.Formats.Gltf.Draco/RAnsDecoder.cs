// Ported from Draco (https://github.com/google/draco), Copyright The Draco Authors, Apache-2.0. See NOTICE.
namespace Sufficit.Graphics.Formats.Gltf.Draco;

/// <summary>Multi-symbol rANS decoder with a precision chosen from the symbol bit length (Draco <c>RAnsSymbolDecoder</c>).</summary>
internal sealed class RAnsDecoder
{
    private const uint IoBase = 256;
    private readonly uint _precision;
    private readonly uint _lowerBound;
    private uint[] _lookup = [];
    private uint[] _probabilities = [];
    private uint[] _cumulative = [];
    private byte[] _data = [];
    private int _base;
    private int _offset;
    private uint _state;

    public RAnsDecoder(int maxBitLength)
    {
        var bits = Math.Clamp(3 * maxBitLength / 2, 12, 20);
        _precision = 1u << bits;
        _lowerBound = _precision * 4;
    }

    public int SymbolCount => _probabilities.Length;

    /// <summary>Reads the probability table.</summary>
    public void ReadTable(DecoderBuffer buffer)
    {
        var count = buffer.ReadVarUInt32();
        if (count / 64 > buffer.Remaining) throw new DracoException("rANS symbol count exceeds the buffer.");
        var probabilities = new uint[count];
        for (uint i = 0; i < count; i++)
        {
            var data = buffer.ReadByte();
            var token = data & 3;
            if (token == 3)
            {
                var run = (uint)(data >> 2);
                if (i + run >= count) throw new DracoException("rANS zero run exceeds the symbol count.");
                i += run; // Entries default to zero.
            }
            else
            {
                var probability = (uint)(data >> 2);
                for (var b = 0; b < token; b++) probability |= (uint)buffer.ReadByte() << (8 * (b + 1) - 2);
                probabilities[i] = probability;
            }
        }
        _probabilities = probabilities;
        if (count == 0) return;
        _cumulative = new uint[count];
        _lookup = new uint[_precision];
        uint cumulative = 0;
        for (uint i = 0; i < count; i++)
        {
            _cumulative[i] = cumulative;
            var next = cumulative + probabilities[i];
            if (next > _precision) throw new DracoException("rANS probabilities exceed the precision.");
            for (var j = cumulative; j < next; j++) _lookup[j] = i;
            cumulative = next;
        }
        if (cumulative != _precision) throw new DracoException("rANS probabilities do not sum to the precision.");
    }

    /// <summary>Reads the encoded byte count and positions the decoder on the data, which is consumed backwards.</summary>
    public void Start(DecoderBuffer buffer)
    {
        var size = buffer.ReadVarUInt64();
        if (size > (ulong)buffer.Remaining) throw new DracoException("rANS data exceeds the buffer.");
        var offset = (int)size;
        _data = buffer.Data;
        _base = buffer.Position;
        buffer.Advance(offset);
        if (offset < 1) throw new DracoException("Empty rANS data.");
        var last = _data[_base + offset - 1];
        switch (last >> 6)
        {
            case 0:
                _offset = offset - 1;
                _state = last & 0x3Fu;
                break;
            case 1:
                if (offset < 2) throw new DracoException("Truncated rANS state.");
                _offset = offset - 2;
                _state = Le(2) & 0x3FFFu;
                break;
            case 2:
                if (offset < 3) throw new DracoException("Truncated rANS state.");
                _offset = offset - 3;
                _state = Le(3) & 0x3FFFFFu;
                break;
            default:
                if (offset < 4) throw new DracoException("Truncated rANS state.");
                _offset = offset - 4;
                _state = Le(4) & 0x3FFFFFFFu;
                break;
        }
        _state += _lowerBound;
        if (_state >= _lowerBound * IoBase) throw new DracoException("Invalid rANS state.");

        uint Le(int bytes)
        {
            uint value = 0;
            for (var i = 0; i < bytes; i++) value |= (uint)_data[_base + offset - bytes + i] << (8 * i);
            return value;
        }
    }

    public uint Read()
    {
        while (_state < _lowerBound && _offset > 0) _state = _state * IoBase + _data[_base + --_offset];
        var quotient = _state / _precision;
        var remainder = _state % _precision;
        var symbol = _lookup[remainder];
        _state = quotient * _probabilities[symbol] + remainder - _cumulative[symbol];
        return symbol;
    }
}
