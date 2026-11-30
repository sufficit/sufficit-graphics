namespace Sufficit.Graphics.WebGpu.Native;

/// <summary>
/// Halves an RGBA8 image with a 2x2 box filter (sides rounded down, at least 1). Used for textures larger than the
/// device's limit, at the size <see cref="TextureSizeLimit"/> decided.
/// </summary>
internal static class ImageHalving
{
    internal static (int Width, int Height, byte[] Rgba) Halve(int width, int height, byte[] rgba)
    {
        var (w, h) = (Math.Max(1, width / 2), Math.Max(1, height / 2));
        var output = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
        {
            var (y0, y1) = (Math.Min(height - 1, y * 2), Math.Min(height - 1, y * 2 + 1));
            for (var x = 0; x < w; x++)
            {
                var (x0, x1) = (Math.Min(width - 1, x * 2), Math.Min(width - 1, x * 2 + 1));
                for (var c = 0; c < 4; c++)
                {
                    var sum = rgba[(y0 * width + x0) * 4 + c] + rgba[(y0 * width + x1) * 4 + c] + rgba[(y1 * width + x0) * 4 + c] + rgba[(y1 * width + x1) * 4 + c];
                    output[(y * w + x) * 4 + c] = (byte)((sum + 2) >> 2);
                }
            }
        }
        return (w, h, output);
    }
}
