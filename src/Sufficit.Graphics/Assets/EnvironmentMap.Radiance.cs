using System.Text;

namespace Sufficit.Graphics.Assets;

public sealed partial class EnvironmentMap
{
    /// <summary>Loads a Radiance RGBE (<c>.hdr</c>) file, flat or run-length encoded, in the standard -Y +X orientation.</summary>
    public static EnvironmentMap FromRadianceHdr(ReadOnlySpan<byte> data)
    {
        var offset = 0;
        var first = Line(data, ref offset);
        if (!first.StartsWith("#?", StringComparison.Ordinal)) throw new FormatException("Not a Radiance HDR file.");
        while (offset < data.Length && Line(data, ref offset).Length > 0) { }
        var size = Line(data, ref offset).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (size.Length != 4 || size[0] != "-Y" || size[2] != "+X") throw new FormatException("Only -Y +X Radiance images are supported.");
        var (height, width) = (int.Parse(size[1]), int.Parse(size[3]));
        var rgb = new float[width * height * 3];
        var scanline = new byte[width * 4];
        for (var y = 0; y < height; y++)
        {
            offset = ReadScanline(data, offset, scanline, width);
            for (var x = 0; x < width; x++)
            {
                // m · 2^(e - 136), as stb_image and three.js decode it. No half-step offset: some writers (gegl) store
                // black as a zero mantissa with a non-zero exponent, which the offset would turn into bright light.
                var e = scanline[x * 4 + 3];
                var scale = e == 0 ? 0 : MathF.ScaleB(1f, e - 136);
                var i = (y * width + x) * 3;
                rgb[i] = scanline[x * 4] * scale;
                rgb[i + 1] = scanline[x * 4 + 1] * scale;
                rgb[i + 2] = scanline[x * 4 + 2] * scale;
            }
        }
        return new EnvironmentMap(width, height, rgb);
    }

    private static string Line(ReadOnlySpan<byte> data, ref int offset)
    {
        var start = offset;
        while (offset < data.Length && data[offset] != '\n') offset++;
        var line = Encoding.ASCII.GetString(data[start..offset]);
        offset++;
        return line.TrimEnd('\r');
    }

    private static int ReadScanline(ReadOnlySpan<byte> data, int offset, byte[] scanline, int width)
    {
        if (offset + 4 > data.Length) throw new FormatException("Truncated Radiance HDR data.");
        // New-style RLE: 2, 2, width high, width low; channels stored separately.
        if (width >= 8 && width < 32768 && data[offset] == 2 && data[offset + 1] == 2 && ((data[offset + 2] << 8) | data[offset + 3]) == width)
        {
            offset += 4;
            for (var c = 0; c < 4; c++)
                for (var x = 0; x < width;)
                {
                    int count = data[offset++];
                    if (count > 128)
                    {
                        count -= 128;
                        var value = data[offset++];
                        for (var k = 0; k < count && x < width; k++) scanline[(x++) * 4 + c] = value;
                    }
                    else
                        for (var k = 0; k < count && x < width; k++) scanline[(x++) * 4 + c] = data[offset++];
                }
            return offset;
        }
        // Flat RGBE.
        data.Slice(offset, width * 4).CopyTo(scanline);
        return offset + width * 4;
    }
}
