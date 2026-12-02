namespace Sufficit.Graphics.Assets;

/// <summary>
/// An encoded image (PNG, JPEG, WebP, KTX2, ...), decoded by the backend, or raw texels (<see cref="FromPixels"/>,
/// <see cref="PixelFormat"/>) uploaded as they are.
/// </summary>
public sealed partial class Image
{
    /// <summary>Optional name.</summary>
    public string? Name { get; set; }

    /// <summary>MIME type such as <c>image/png</c>.</summary>
    public string MimeType { get; set; } = "image/png";

    /// <summary>Encoded bytes, or the texels of a raw image. Empty when only <see cref="Uri"/> is known.</summary>
    public ReadOnlyMemory<byte> Data { get; set; }

    /// <summary>Original location, kept for diagnostics and lazy loading.</summary>
    public string? Uri { get; set; }

    /// <summary>Guesses the MIME type from the file signature, falling back to the extension.</summary>
    public static string DetectMimeType(ReadOnlySpan<byte> data, string? fileName = null)
    {
        if (data.Length >= 8 && data[0] == 0x89 && data[1] == 'P' && data[2] == 'N' && data[3] == 'G') return "image/png";
        if (data.Length >= 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF) return "image/jpeg";
        if (data.Length >= 12 && data[0] == 'R' && data[1] == 'I' && data[2] == 'F' && data[3] == 'F' &&
            data[8] == 'W' && data[9] == 'E' && data[10] == 'B' && data[11] == 'P') return "image/webp";
        if (data.Length >= 12 && data[0] == 0xAB && data[1] == 'K' && data[2] == 'T' && data[3] == 'X') return "image/ktx2";
        return Path.GetExtension(fileName ?? string.Empty).ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".webp" => "image/webp",
            ".ktx2" => "image/ktx2",
            ".bmp" => "image/bmp",
            ".tga" => "image/x-tga",
            ".gif" => "image/gif",
            _ => "image/png"
        };
    }
}
