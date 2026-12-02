using System.Runtime.InteropServices;

namespace Sufficit.Graphics.Assets;

public sealed partial class Image
{
    /// <summary>Layout of <see cref="Data"/>: <see cref="ImagePixelFormat.Encoded"/> for a file, otherwise raw texels.</summary>
    public ImagePixelFormat PixelFormat { get; private set; }

    /// <summary>Width in texels of a raw image (0 for an encoded one: read it from the file).</summary>
    public int Width { get; private set; }

    /// <summary>Height in texels of a raw image (0 for an encoded one).</summary>
    public int Height { get; private set; }

    /// <summary>True when <see cref="Data"/> holds raw texels rather than an encoded file.</summary>
    public bool IsRaw => PixelFormat != ImagePixelFormat.Encoded;

    /// <summary>
    /// Incremented by <see cref="SetPixels"/> and <see cref="MarkPixelsChanged"/>. Renderers compare it every frame and
    /// write the new texels into the texture they already have (same size and format, mips regenerated on the GPU).
    /// </summary>
    public int Version { get; private set; }

    /// <summary>Bytes per texel of a raw format (0 for <see cref="ImagePixelFormat.Encoded"/>).</summary>
    public static int BytesPerTexel(ImagePixelFormat format) => format switch
    {
        ImagePixelFormat.Rgba8 => 4,
        ImagePixelFormat.Rgba16Float => 8,
        ImagePixelFormat.R8 => 1,
        _ => 0,
    };

    /// <summary>
    /// An image of raw texels, uploaded as they are: no PNG encode in C#, no decode in the executor. The renderers build
    /// the mip chain on the GPU as they do for decoded images, count the texture in their memory estimate, and pick up
    /// later edits through <see cref="SetPixels"/>. The texels are copied into an array the image owns
    /// (<see cref="Pixels"/>).
    /// </summary>
    /// <param name="width">Width in texels.</param>
    /// <param name="height">Height in texels.</param>
    /// <param name="pixels">Width x height texels in <paramref name="format"/>, row-major from the top.</param>
    /// <param name="format">A raw format.</param>
    /// <param name="name">Optional name.</param>
    public static Image FromPixels(int width, int height, ReadOnlySpan<byte> pixels, ImagePixelFormat format = ImagePixelFormat.Rgba8, string? name = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        var texel = BytesPerTexel(format);
        if (texel == 0) throw new ArgumentException("Use a raw pixel format; encoded files go in Data.", nameof(format));
        if (pixels.Length != (long)width * height * texel)
            throw new ArgumentException($"Expected width * height * {texel} bytes for {format}.", nameof(pixels));
        return new Image { Name = name, MimeType = RawMimeType, PixelFormat = format, Width = width, Height = height, Data = pixels.ToArray() };
    }

    /// <summary>The MIME type of raw images (not a file format; <see cref="EncodePng"/> gives one).</summary>
    public const string RawMimeType = "application/x-sufficit-pixels";

    /// <summary>The texels of a raw image, editable in place (call <see cref="MarkPixelsChanged"/> afterwards).</summary>
    public Span<byte> Pixels => IsRaw && MemoryMarshal.TryGetArray(Data, out var segment) ? segment.AsSpan() : throw new InvalidOperationException("Only a raw image (FromPixels) has editable pixels.");

    /// <summary>
    /// Replaces the texels of a raw image with <paramref name="pixels"/> (same size and format), without allocating, and
    /// increments <see cref="Version"/>: the renderers update the texture in place on their next frame.
    /// </summary>
    public void SetPixels(ReadOnlySpan<byte> pixels)
    {
        var target = Pixels;
        if (pixels.Length != target.Length)
            throw new ArgumentException($"Expected {target.Length} bytes ({Width}x{Height} {PixelFormat}); create a new image for another size.", nameof(pixels));
        pixels.CopyTo(target);
        Version++;
    }

    /// <summary>Tells the renderers that <see cref="Pixels"/> was edited in place.</summary>
    public void MarkPixelsChanged()
    {
        _ = Pixels;
        Version++;
    }

    /// <summary>
    /// The image as a PNG file: RGBA8 as it is, R8 as grey, RGBA16F clamped to [0, 1] and quantised (no transfer function
    /// applied). For glTF export and debugging; the renderers upload the raw texels.
    /// </summary>
    public byte[] EncodePng()
    {
        if (!IsRaw) throw new InvalidOperationException("EncodePng converts raw images; an encoded image already has its file in Data.");
        return PngWriter.Encode(Width, Height, ToRgba8(Data.Span, PixelFormat));
    }

    /// <summary>Converts raw texels of <paramref name="format"/> to RGBA8 (R8 as grey, half floats clamped).</summary>
    internal static ReadOnlySpan<byte> ToRgba8(ReadOnlySpan<byte> texels, ImagePixelFormat format)
    {
        switch (format)
        {
            case ImagePixelFormat.Rgba8: return texels;
            case ImagePixelFormat.R8:
            {
                var rgba = new byte[texels.Length * 4];
                for (var i = 0; i < texels.Length; i++) (rgba[i * 4], rgba[i * 4 + 1], rgba[i * 4 + 2], rgba[i * 4 + 3]) = (texels[i], texels[i], texels[i], 255);
                return rgba;
            }
            case ImagePixelFormat.Rgba16Float:
            {
                var halves = MemoryMarshal.Cast<byte, Half>(texels);
                var rgba = new byte[halves.Length];
                for (var i = 0; i < halves.Length; i++) rgba[i] = (byte)MathF.Round(Math.Clamp((float)halves[i], 0f, 1f) * 255);
                return rgba;
            }
            default: throw new ArgumentOutOfRangeException(nameof(format));
        }
    }
}
