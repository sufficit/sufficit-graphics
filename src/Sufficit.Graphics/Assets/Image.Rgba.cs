namespace Sufficit.Graphics.Assets;

public sealed partial class Image
{
    /// <summary>
    /// An image from raw 8-bit RGBA pixels, row-major from the top, encoded as PNG (renderers upload encoded images).
    /// Meant for small procedural textures such as terrain splat maps (<see cref="TerrainLayers.Splat"/>).
    /// </summary>
    public static Image FromRgba(int width, int height, ReadOnlySpan<byte> rgba, string? name = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        if (rgba.Length != width * height * 4) throw new ArgumentException("Expected width * height * 4 bytes.", nameof(rgba));
        return new Image { Name = name, MimeType = "image/png", Data = PngWriter.Encode(width, height, rgba) };
    }
}
