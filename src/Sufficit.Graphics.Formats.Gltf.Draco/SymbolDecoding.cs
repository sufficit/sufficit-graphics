// Ported from Draco (https://github.com/google/draco), Copyright The Draco Authors, Apache-2.0. See NOTICE.
namespace Sufficit.Graphics.Formats.Gltf.Draco;

/// <summary>Entropy-coded integer arrays (Draco <c>DecodeSymbols</c>): tagged bit lengths or raw rANS symbols.</summary>
internal static class SymbolDecoding
{
    private const byte Tagged = 0, Raw = 1;

    public static void Decode(int count, int components, DecoderBuffer buffer, Span<uint> output)
    {
        if (count == 0) return;
        if (output.Length < count) throw new DracoException("Symbol output is too small.");
        var scheme = buffer.ReadByte();
        if (scheme == Tagged) DecodeTagged(count, components, buffer, output);
        else if (scheme == Raw) DecodeRaw(count, buffer, output);
        else throw new DracoException($"Unknown symbol coding scheme {scheme}.");
    }

    private static void DecodeTagged(int count, int components, DecoderBuffer buffer, Span<uint> output)
    {
        var tags = new RAnsDecoder(5);
        tags.ReadTable(buffer);
        tags.Start(buffer);
        if (tags.SymbolCount == 0) throw new DracoException("Tagged symbols without a tag table.");
        buffer.StartBitDecoding(false);
        var id = 0;
        for (var i = 0; i < count; i += components)
        {
            var bits = (int)tags.Read();
            if (bits > 32) throw new DracoException("Tagged symbol is longer than 32 bits.");
            for (var j = 0; j < components; j++)
            {
                if (id >= count) throw new DracoException("Tagged symbols exceed the value count.");
                output[id++] = buffer.ReadBits(bits);
            }
        }
        buffer.EndBitDecoding();
    }

    private static void DecodeRaw(int count, DecoderBuffer buffer, Span<uint> output)
    {
        var maxBitLength = buffer.ReadByte();
        if (maxBitLength is < 1 or > 18) throw new DracoException($"Invalid raw symbol bit length {maxBitLength}.");
        var decoder = new RAnsDecoder(maxBitLength);
        decoder.ReadTable(buffer);
        if (decoder.SymbolCount == 0) throw new DracoException("Raw symbols without a probability table.");
        decoder.Start(buffer);
        for (var i = 0; i < count; i++) output[i] = decoder.Read();
    }

    /// <summary>Zig-zag style mapping used by Draco: even values are positive, odd ones negative.</summary>
    public static int ToSigned(uint value) => (value & 1) == 0 ? (int)(value >> 1) : -(int)(value >> 1) - 1;
}
