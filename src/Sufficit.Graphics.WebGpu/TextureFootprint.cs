using System.Buffers.Binary;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// GPU bytes of an encoded texture, read from its header without decoding: PNG, JPEG, WebP, BMP and KTX2. Decoded images
/// are RGBA8 with a full mip chain, as both executors upload them. Basis Universal KTX2 files are counted as 4x4 blocks of
/// 16 bytes (BC7 or ASTC, which the executors prefer); a device without block formats transcodes to RGBA8 and uses four
/// times more. Unknown formats count as zero.
/// </summary>
internal static class TextureFootprint
{
    internal static long Bytes(ReadOnlySpan<byte> data, string? mime, int maxDimension = 0)
    {
        if (IsKtx2(data))
        {
            // A KTX2 file above the device limit is replaced by a white texel (TextureSizeLimit).
            return maxDimension > 0 && TryReadKtx2Size(data, out var w, out var h) && Math.Max(w, h) > maxDimension ? 4 : Ktx2Bytes(data);
        }
        if (!TryReadSize(data, mime, out var width, out var height)) return 0;
        if (maxDimension > 0) (width, height) = TextureSizeLimit.Fit(width, height, maxDimension);
        return MipChain(width, height, 0, 4);
    }

    /// <summary>GPU bytes of <paramref name="image"/>: raw images at their format's texel size with a full mip chain.</summary>
    internal static long Bytes(Assets.Image image, int maxDimension = 0)
    {
        if (!image.IsRaw) return Bytes(image.Data.Span, image.MimeType, maxDimension);
        var (width, height) = maxDimension > 0 ? TextureSizeLimit.Fit(image.Width, image.Height, maxDimension) : (image.Width, image.Height);
        return MipChain(width, height, 0, Assets.Image.BytesPerTexel(image.PixelFormat));
    }

    /// <summary>Pixel size of a KTX2 file from its header.</summary>
    internal static bool TryReadKtx2Size(ReadOnlySpan<byte> d, out int width, out int height)
    {
        (width, height) = (0, 0);
        if (!IsKtx2(d)) return false;
        (width, height) = ((int)BinaryPrimitives.ReadUInt32LittleEndian(d[20..]), (int)Math.Max(1u, BinaryPrimitives.ReadUInt32LittleEndian(d[24..])));
        return width > 0;
    }

    /// <summary>Bytes of a 2D texture with <paramref name="levels"/> mips (0: the full chain) at <paramref name="texelBytes"/> per texel.</summary>
    internal static long MipChain(long width, long height, int levels, long texelBytes)
    {
        if (levels <= 0) levels = (int)Math.Floor(Math.Log2(Math.Max(1, Math.Max(width, height)))) + 1;
        long total = 0;
        for (var level = 0; level < levels; level++) total += Math.Max(1, width >> level) * Math.Max(1, height >> level) * texelBytes;
        return total;
    }

    internal static bool TryReadSize(ReadOnlySpan<byte> d, string? mime, out int width, out int height)
    {
        (width, height) = (0, 0);
        if (d.Length >= 24 && d[0] == 0x89 && d[1] == (byte)'P' && d[2] == (byte)'N' && d[3] == (byte)'G')
            (width, height) = (BinaryPrimitives.ReadInt32BigEndian(d[16..]), BinaryPrimitives.ReadInt32BigEndian(d[20..]));
        else if (d.Length >= 4 && d[0] == 0xFF && d[1] == 0xD8) (width, height) = Jpeg(d);
        else if (d.Length >= 30 && d[..4].SequenceEqual("RIFF"u8) && d.Slice(8, 4).SequenceEqual("WEBP"u8)) (width, height) = WebP(d);
        else if (d.Length >= 26 && d[0] == (byte)'B' && d[1] == (byte)'M')
            (width, height) = (BinaryPrimitives.ReadInt32LittleEndian(d[18..]), Math.Abs(BinaryPrimitives.ReadInt32LittleEndian(d[22..])));
        else if (d.Length >= 18 && mime is "image/x-tga" or "image/tga" or "image/x-targa")
            (width, height) = (BinaryPrimitives.ReadUInt16LittleEndian(d[12..]), BinaryPrimitives.ReadUInt16LittleEndian(d[14..]));
        return width > 0 && height > 0;
    }

    private static bool IsKtx2(ReadOnlySpan<byte> d) => d.Length >= 48 && d[0] == 0xAB && d[1] == (byte)'K' && d[2] == (byte)'T' && d[3] == (byte)'X'
        && d[5] == (byte)'2';

    // Header: vkFormat at 12, pixel width and height at 20 and 24, level count at 40 (0 means one level).
    private static long Ktx2Bytes(ReadOnlySpan<byte> d)
    {
        var format = BinaryPrimitives.ReadUInt32LittleEndian(d[12..]);
        var (width, height) = (BinaryPrimitives.ReadUInt32LittleEndian(d[20..]), Math.Max(1u, BinaryPrimitives.ReadUInt32LittleEndian(d[24..])));
        var levels = (int)Math.Max(1u, BinaryPrimitives.ReadUInt32LittleEndian(d[40..]));
        // Uncompressed single-level files get their mips on the GPU (RGBA8).
        if (format != 0) return MipChain(width, height, levels == 1 ? 0 : levels, 4);
        long total = 0;
        for (var level = 0; level < levels; level++)
            total += ((Math.Max(1, width >> level) + 3) / 4) * ((Math.Max(1, height >> level) + 3) / 4) * 16L;
        return total;
    }

    // Start-of-frame markers (C0 to CF except DHT C4, JPG C8 and DAC CC) hold the height, then the width.
    private static (int, int) Jpeg(ReadOnlySpan<byte> d)
    {
        var i = 2;
        while (i + 9 < d.Length)
        {
            if (d[i] != 0xFF) { i++; continue; }
            var marker = d[i + 1];
            if (marker is 0xD8 or 0x01 or (>= 0xD0 and <= 0xD7) or 0xFF) { i += marker == 0xFF ? 1 : 2; continue; }
            if (marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC)
                return (BinaryPrimitives.ReadUInt16BigEndian(d[(i + 7)..]), BinaryPrimitives.ReadUInt16BigEndian(d[(i + 5)..]));
            i += 2 + BinaryPrimitives.ReadUInt16BigEndian(d[(i + 2)..]);
        }
        return (0, 0);
    }

    private static (int, int) WebP(ReadOnlySpan<byte> d)
    {
        var chunk = d.Slice(12, 4);
        if (chunk.SequenceEqual("VP8 "u8)) return (BinaryPrimitives.ReadUInt16LittleEndian(d[26..]) & 0x3FFF, BinaryPrimitives.ReadUInt16LittleEndian(d[28..]) & 0x3FFF);
        if (chunk.SequenceEqual("VP8L"u8))
        {
            var bits = BinaryPrimitives.ReadUInt32LittleEndian(d[21..]);
            return ((int)(bits & 0x3FFF) + 1, (int)((bits >> 14) & 0x3FFF) + 1);
        }
        if (chunk.SequenceEqual("VP8X"u8)) return ((d[24] | d[25] << 8 | d[26] << 16) + 1, (d[27] | d[28] << 8 | d[29] << 16) + 1);
        return (0, 0);
    }
}
