using System.Numerics;
using System.Runtime.InteropServices;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Pixels read back from a rendered frame (<see cref="WebGpuRenderer.ReadPixelsAsync"/>, <c>NativeRenderer.ReadPixels</c>):
/// tightly packed rows from the top, RGBA8 for <see cref="PixelSource.Output"/> (display-encoded, as on the screen) and
/// RGBA16F for <see cref="PixelSource.LinearScene"/> (linear).
/// </summary>
public sealed class FramePixels
{
    /// <summary>Wraps texels.</summary>
    /// <param name="width">Width in pixels.</param>
    /// <param name="height">Height in pixels.</param>
    /// <param name="format"><see cref="ImagePixelFormat.Rgba8"/> or <see cref="ImagePixelFormat.Rgba16Float"/>.</param>
    /// <param name="data">Width x height texels.</param>
    public FramePixels(int width, int height, ImagePixelFormat format, byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (format is not (ImagePixelFormat.Rgba8 or ImagePixelFormat.Rgba16Float)) throw new ArgumentOutOfRangeException(nameof(format));
        if (width < 0 || height < 0 || data.Length != (long)width * height * Image.BytesPerTexel(format))
            throw new ArgumentException("The pixel data does not match the size.", nameof(data));
        (Width, Height, Format, Data) = (width, height, format, data);
    }

    /// <summary>Width in pixels (0 when the region missed the image).</summary>
    public int Width { get; }
    /// <summary>Height in pixels.</summary>
    public int Height { get; }
    /// <summary>Texel layout of <see cref="Data"/>.</summary>
    public ImagePixelFormat Format { get; }
    /// <summary>The texels, row-major from the top.</summary>
    public byte[] Data { get; }

    /// <summary>
    /// The pixel at (<paramref name="x"/>, <paramref name="y"/>): RGBA8 scaled to [0, 1] (still display-encoded), RGBA16F
    /// as the linear values it holds.
    /// </summary>
    public Vector4 GetPixel(int x, int y)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(x);
        ArgumentOutOfRangeException.ThrowIfNegative(y);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(x, Width);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(y, Height);
        var i = y * Width + x;
        if (Format == ImagePixelFormat.Rgba8) return new Vector4(Data[i * 4], Data[i * 4 + 1], Data[i * 4 + 2], Data[i * 4 + 3]) / 255f;
        var h = MemoryMarshal.Cast<byte, Half>(Data.AsSpan(i * 8, 8));
        return new Vector4((float)h[0], (float)h[1], (float)h[2], (float)h[3]);
    }

    /// <summary>The mean of every pixel, in the units of <see cref="GetPixel"/> (for brightness checks such as parity scenarios).</summary>
    public Vector4 Average()
    {
        var count = (long)Width * Height;
        if (count == 0) return Vector4.Zero;
        if (Format == ImagePixelFormat.Rgba8)
        {
            long r = 0, g = 0, b = 0, a = 0;
            for (var i = 0; i < Data.Length; i += 4) { r += Data[i]; g += Data[i + 1]; b += Data[i + 2]; a += Data[i + 3]; }
            return new Vector4(r, g, b, a) / (255f * count);
        }
        var halves = MemoryMarshal.Cast<byte, Half>(Data.AsSpan());
        double sr = 0, sg = 0, sb = 0, sa = 0;
        for (var i = 0; i < halves.Length; i += 4) { sr += (float)halves[i]; sg += (float)halves[i + 1]; sb += (float)halves[i + 2]; sa += (float)halves[i + 3]; }
        return new Vector4((float)(sr / count), (float)(sg / count), (float)(sb / count), (float)(sa / count));
    }

    /// <summary>The pixels as a raw image (to upload as a texture or to encode with <see cref="Image.EncodePng"/>).</summary>
    public Image ToImage(string? name = null) => Image.FromPixels(Math.Max(1, Width), Math.Max(1, Height),
        Width * Height == 0 ? new byte[Image.BytesPerTexel(Format)] : Data, Format, name);

    /// <summary>
    /// A PNG file of the pixels: RGBA8 as they are; RGBA16F clamped to [0, 1] without a transfer function (use
    /// <see cref="PixelSource.Output"/> for an image that looks like the screen).
    /// </summary>
    public byte[] EncodePng() => ToImage().EncodePng();
}
