using System.Buffers.Binary;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// The bytes both executors return for a pixel readback, and their unpacking (shared, so both renderers read pixels the
/// same way): a 16-byte header of four little-endian 32-bit words (width, height, bytes per row, texture format: 0 RGBA8, 1
/// BGRA8 such as a canvas in its preferred format, 2 RGBA16F) followed by the rows exactly as <c>copyTextureToBuffer</c>
/// wrote them (each padded to 256 bytes). Unpacking drops the padding and swaps BGRA to RGBA.
/// </summary>
internal static class PixelReadback
{
    internal const int HeaderBytes = 16;
    internal const uint Rgba8 = 0, Bgra8 = 1, Rgba16Float = 2;

    /// <summary>Bytes per row of a texture-to-buffer copy (aligned to 256 bytes, as WebGPU requires).</summary>
    internal static int RowBytes(int width, int texelBytes) => (width * texelBytes + 255) & ~255;

    /// <summary>Writes the header in front of the copied rows.</summary>
    internal static void WriteHeader(Span<byte> target, int width, int height, int rowBytes, uint format)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(target, (uint)width);
        BinaryPrimitives.WriteUInt32LittleEndian(target[4..], (uint)height);
        BinaryPrimitives.WriteUInt32LittleEndian(target[8..], (uint)rowBytes);
        BinaryPrimitives.WriteUInt32LittleEndian(target[12..], format);
    }

    /// <summary>Clamps <paramref name="region"/> to a <paramref name="width"/> x <paramref name="height"/> image.</summary>
    internal static (int X, int Y, int Width, int Height) Clamp(PixelRegion region, int width, int height)
    {
        var x = Math.Clamp(region.X, 0, width);
        var y = Math.Clamp(region.Y, 0, height);
        var w = Math.Min(region.Width > 0 ? region.Width : width, width - x);
        var h = Math.Min(region.Height > 0 ? region.Height : height, height - y);
        return (x, y, Math.Max(0, w), Math.Max(0, h));
    }

    /// <summary>Tightly packed RGBA8 or RGBA16F pixels from an executor's readback bytes.</summary>
    internal static FramePixels Unpack(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < HeaderBytes) throw new InvalidDataException("A pixel readback needs its 16-byte header.");
        var width = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes);
        var height = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes[4..]);
        var row = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes[8..]);
        var code = BinaryPrimitives.ReadUInt32LittleEndian(bytes[12..]);
        var format = code == Rgba16Float ? ImagePixelFormat.Rgba16Float : code is Rgba8 or Bgra8 ? ImagePixelFormat.Rgba8
            : throw new InvalidDataException($"Unknown readback format {code}.");
        var tight = width * Image.BytesPerTexel(format);
        if (row < tight || bytes.Length < HeaderBytes + (long)row * Math.Max(0, height - 1) + (height > 0 ? tight : 0))
            throw new InvalidDataException("The pixel readback is shorter than its header says.");
        var data = new byte[tight * height];
        var rows = bytes[HeaderBytes..];
        for (var y = 0; y < height; y++) rows.Slice(y * row, tight).CopyTo(data.AsSpan(y * tight));
        if (code == Bgra8)
            for (var i = 0; i < data.Length; i += 4) (data[i], data[i + 2]) = (data[i + 2], data[i]);
        return new FramePixels(width, height, format, data);
    }
}
