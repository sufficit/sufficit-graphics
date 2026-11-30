using Sdcb.SimdCodecs.Webp;
using StbImageSharp;

namespace Sufficit.Graphics.WebGpu.Native;

/// <summary>
/// Decodes the encoded images glTF textures carry into RGBA8: PNG, JPEG, BMP and TGA with StbImageSharp, and WebP
/// (<c>EXT_texture_webp</c>, lossy, lossless and with alpha) with the managed Sdcb.SimdCodecs.Webp decoder. The format is
/// read from the bytes, not from the MIME type, as the browser does.
/// </summary>
internal static class TextureDecoder
{
    /// <summary>Whether <paramref name="data"/> starts with a WebP header (<c>RIFF....WEBP</c>).</summary>
    internal static bool IsWebp(ReadOnlySpan<byte> data) =>
        data.Length >= 12 && data[..4].SequenceEqual("RIFF"u8) && data.Slice(8, 4).SequenceEqual("WEBP"u8);

    /// <summary>Decodes to tightly packed RGBA8 rows, top row first.</summary>
    internal static (int Width, int Height, byte[] Rgba) Decode(ReadOnlySpan<byte> data)
    {
        if (IsWebp(data))
        {
            var webp = WebpDecoder.Decode(data, CancellationToken.None);
            return (webp.Width, webp.Height, webp.Rgba);
        }
        var image = ImageResult.FromMemory(data.ToArray(), ColorComponents.RedGreenBlueAlpha);
        return (image.Width, image.Height, image.Data);
    }
}
