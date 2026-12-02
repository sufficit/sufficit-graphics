using System.Runtime.InteropServices;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Raw images (<see cref="Image.FromPixels"/>) on their way to an executor. C# decides the GPU format and writes it with the
/// texel size into the MIME type of <c>createTexture</c>/<c>updateTexture</c>
/// (<c>application/x-sufficit-texels;format=rgba8unorm-srgb;bpt=4</c>), and passes the size as the call's width and height;
/// the executors parse it, write the texels with <c>writeTexture</c> and build the mips as for a decoded image. The capture
/// format records the call unchanged.
/// </summary>
internal static class RawTexels
{
    private const string Prefix = "application/x-sufficit-texels;format=";

    /// <summary>The WebGPU format of a raw image in a slot that is read as sRGB or linear.</summary>
    internal static string Format(ImagePixelFormat format, bool srgb) => format switch
    {
        ImagePixelFormat.Rgba8 => srgb ? "rgba8unorm-srgb" : "rgba8unorm",
        ImagePixelFormat.Rgba16Float => "rgba16float",
        ImagePixelFormat.R8 => "r8unorm",
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Not a raw pixel format."),
    };

    /// <summary>The MIME type sent to the executor for a raw image.</summary>
    internal static string Mime(ImagePixelFormat format, bool srgb) => $"{Prefix}{Format(format, srgb)};bpt={Image.BytesPerTexel(format)}";

    /// <summary>Reads the GPU format and bytes per texel back from a MIME type written by <see cref="Mime"/>.</summary>
    internal static bool TryParse(string? mime, out string format, out int bytesPerTexel)
    {
        (format, bytesPerTexel) = ("", 0);
        if (mime is null || !mime.StartsWith(Prefix, StringComparison.Ordinal)) return false;
        var rest = mime.AsSpan(Prefix.Length);
        var separator = rest.IndexOf(";bpt=", StringComparison.Ordinal);
        if (separator <= 0 || !int.TryParse(rest[(separator + 5)..], out bytesPerTexel) || bytesPerTexel <= 0) return false;
        format = rest[..separator].ToString();
        return true;
    }

    /// <summary>Halves raw texels with a 2x2 box filter (sides rounded down, at least 1), per channel.</summary>
    internal static (int Width, int Height, byte[] Texels) Halve(ImagePixelFormat format, int width, int height, ReadOnlySpan<byte> texels)
    {
        var (w, h) = (Math.Max(1, width / 2), Math.Max(1, height / 2));
        var output = new byte[w * h * Image.BytesPerTexel(format)];
        if (format == ImagePixelFormat.Rgba16Float)
        {
            var source = MemoryMarshal.Cast<byte, Half>(texels);
            var target = MemoryMarshal.Cast<byte, Half>(output.AsSpan());
            for (var y = 0; y < h; y++)
            {
                var (y0, y1) = (Math.Min(height - 1, y * 2), Math.Min(height - 1, y * 2 + 1));
                for (var x = 0; x < w; x++)
                {
                    var (x0, x1) = (Math.Min(width - 1, x * 2), Math.Min(width - 1, x * 2 + 1));
                    for (var c = 0; c < 4; c++)
                        target[(y * w + x) * 4 + c] = (Half)(((float)source[(y0 * width + x0) * 4 + c] + (float)source[(y0 * width + x1) * 4 + c]
                            + (float)source[(y1 * width + x0) * 4 + c] + (float)source[(y1 * width + x1) * 4 + c]) / 4);
                }
            }
            return (w, h, output);
        }
        var channels = Image.BytesPerTexel(format);
        for (var y = 0; y < h; y++)
        {
            var (y0, y1) = (Math.Min(height - 1, y * 2), Math.Min(height - 1, y * 2 + 1));
            for (var x = 0; x < w; x++)
            {
                var (x0, x1) = (Math.Min(width - 1, x * 2), Math.Min(width - 1, x * 2 + 1));
                for (var c = 0; c < channels; c++)
                {
                    var sum = texels[(y0 * width + x0) * channels + c] + texels[(y0 * width + x1) * channels + c]
                        + texels[(y1 * width + x0) * channels + c] + texels[(y1 * width + x1) * channels + c];
                    output[(y * w + x) * channels + c] = (byte)((sum + 2) >> 2);
                }
            }
        }
        return (w, h, output);
    }
}
