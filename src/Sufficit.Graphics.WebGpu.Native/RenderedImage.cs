using StbImageSharp;

namespace Sufficit.Graphics.WebGpu.Native;

/// <summary>An image in tightly packed RGBA8 rows, top row first (display-encoded, like a canvas capture).</summary>
public sealed class RenderedImage
{
    /// <summary>Wraps pixels.</summary>
    /// <param name="width">Width in pixels.</param>
    /// <param name="height">Height in pixels.</param>
    /// <param name="rgba">Width x height x 4 bytes.</param>
    public RenderedImage(int width, int height, byte[] rgba)
    {
        ArgumentNullException.ThrowIfNull(rgba);
        if (width <= 0 || height <= 0 || rgba.Length != width * height * 4) throw new ArgumentException("The pixel data does not match the size.", nameof(rgba));
        (Width, Height, Rgba) = (width, height, rgba);
    }

    /// <summary>Width in pixels.</summary>
    public int Width { get; }
    /// <summary>Height in pixels.</summary>
    public int Height { get; }
    /// <summary>RGBA8 pixels.</summary>
    public byte[] Rgba { get; }

    /// <summary>Decodes a PNG, JPEG, BMP or TGA image.</summary>
    public static RenderedImage Decode(byte[] encoded)
    {
        var image = ImageResult.FromMemory(encoded, ColorComponents.RedGreenBlueAlpha);
        return new RenderedImage(image.Width, image.Height, image.Data);
    }

    /// <summary>Loads an image file (see <see cref="Decode"/>).</summary>
    public static RenderedImage Load(string path) => Decode(File.ReadAllBytes(path));

    /// <summary>Encodes the image as an RGBA PNG.</summary>
    public byte[] EncodePng() => PngEncoder.Encode(Width, Height, Rgba);

    /// <summary>Writes the image as a PNG file.</summary>
    public void SavePng(string path) => File.WriteAllBytes(path, EncodePng());

    /// <summary>Compares RGB with <paramref name="other"/> (alpha is ignored, like the visual tests).</summary>
    /// <param name="other">Image of the same size.</param>
    /// <param name="threshold">Levels above which a pixel counts as off.</param>
    public ImageComparison Compare(RenderedImage other, int threshold = 24)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (other.Width != Width || other.Height != Height)
            throw new ArgumentException($"Sizes differ: {Width}x{Height} and {other.Width}x{other.Height}.", nameof(other));
        double total = 0;
        var off = 0;
        var (a, b) = (Rgba, other.Rgba);
        for (var i = 0; i < a.Length; i += 4)
        {
            int dr = Math.Abs(a[i] - b[i]), dg = Math.Abs(a[i + 1] - b[i + 1]), db = Math.Abs(a[i + 2] - b[i + 2]);
            total += (dr + dg + db) / 3.0;
            if (Math.Max(dr, Math.Max(dg, db)) > threshold) off++;
        }
        var pixels = a.Length / 4;
        return new ImageComparison(total / pixels, (double)off / pixels, threshold);
    }
}
