using System.Numerics;
using System.Runtime.InteropServices;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.WebGpu;
using Sufficit.Graphics.WebGpu.Native;

namespace Sufficit.Graphics.Tests;

/// <summary>C34: the readback bytes both executors return unpack the same way (padding, BGRA canvases, half floats, regions).</summary>
public class PixelReadbackTests
{
    // An executor's reply: header, then rows padded to 256 bytes.
    private static byte[] Reply(int width, int height, uint format, int texelBytes, Func<int, int, int, byte> texel)
    {
        var row = PixelReadback.RowBytes(width, texelBytes);
        var bytes = new byte[PixelReadback.HeaderBytes + row * height];
        PixelReadback.WriteHeader(bytes, width, height, row, format);
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width * texelBytes; x++) bytes[PixelReadback.HeaderBytes + y * row + x] = texel(x / texelBytes, y, x % texelBytes);
        for (var y = 0; y < height; y++)
            for (var x = width * texelBytes; x < row; x++) bytes[PixelReadback.HeaderBytes + y * row + x] = 0xEE;
        return bytes;
    }

    [Fact]
    public void RowsLosePaddingAndKeepTheirOrder()
    {
        Assert.Equal(256, PixelReadback.RowBytes(3, 4));
        Assert.Equal(512, PixelReadback.RowBytes(65, 4));
        Assert.Equal(256, PixelReadback.RowBytes(32, 8));
        var pixels = PixelReadback.Unpack(Reply(3, 2, PixelReadback.Rgba8, 4, (x, y, c) => (byte)(y * 100 + x * 10 + c)));
        Assert.Equal((3, 2, ImagePixelFormat.Rgba8), (pixels.Width, pixels.Height, pixels.Format));
        Assert.Equal(3 * 2 * 4, pixels.Data.Length);
        Assert.DoesNotContain((byte)0xEE, pixels.Data);
        Assert.Equal(new byte[] { 120, 121, 122, 123 }, pixels.Data.AsSpan((1 * 3 + 2) * 4, 4).ToArray());
        Assert.Equal(new Vector4(120, 121, 122, 123) / 255f, pixels.GetPixel(2, 1));
    }

    [Fact]
    public void BgraCanvasesComeBackAsRgba()
    {
        var pixels = PixelReadback.Unpack(Reply(2, 1, PixelReadback.Bgra8, 4, (x, _, c) => c switch { 0 => 30, 1 => 20, 2 => 10, _ => 255 }));
        Assert.Equal(new byte[] { 10, 20, 30, 255, 10, 20, 30, 255 }, pixels.Data);
    }

    [Fact]
    public void LinearSceneTexelsAreHalfFloats()
    {
        var values = new Half[] { (Half)0.25f, (Half)4f, (Half)0f, (Half)1f };
        var bytes = MemoryMarshal.AsBytes(values.AsSpan()).ToArray();
        var pixels = PixelReadback.Unpack(Reply(2, 2, PixelReadback.Rgba16Float, 8, (_, _, c) => bytes[c]));
        Assert.Equal(ImagePixelFormat.Rgba16Float, pixels.Format);
        Assert.Equal(new Vector4(.25f, 4, 0, 1), pixels.GetPixel(1, 1));
        Assert.Equal(new Vector4(.25f, 4, 0, 1), pixels.Average());
        Assert.Equal(new byte[] { 64, 255, 0, 255 }, RenderedImage.Decode(pixels.EncodePng()).Rgba[..4]);
    }

    [Fact]
    public void RegionsAreCutAtTheEdges()
    {
        Assert.Equal((0, 0, 640, 480), PixelReadback.Clamp(PixelRegion.Full, 640, 480));
        Assert.Equal((600, 10, 40, 470), PixelReadback.Clamp(new PixelRegion(600, 10, 100, 0), 640, 480));
        Assert.Equal((640, 0, 0, 1), PixelReadback.Clamp(new PixelRegion(700, -5, 1, 1), 640, 480));
        var empty = PixelReadback.Unpack(Reply(0, 0, PixelReadback.Rgba8, 4, (_, _, _) => 0));
        Assert.Equal((0, 0, 0), (empty.Width, empty.Height, empty.Data.Length));
        Assert.Equal(Vector4.Zero, empty.Average());
    }

    [Fact]
    public void MalformedRepliesAreRejected()
    {
        Assert.Throws<InvalidDataException>(() => PixelReadback.Unpack(new byte[8]));
        var shortReply = Reply(4, 4, PixelReadback.Rgba8, 4, (_, _, _) => 1)[..300];
        Assert.Throws<InvalidDataException>(() => PixelReadback.Unpack(shortReply));
        var unknown = Reply(1, 1, 9, 4, (_, _, _) => 1);
        Assert.Throws<InvalidDataException>(() => PixelReadback.Unpack(unknown));
    }

    [Fact]
    public void FramePixelsAverageAndConvert()
    {
        var pixels = new FramePixels(2, 1, ImagePixelFormat.Rgba8, [0, 0, 0, 255, 255, 51, 102, 255]);
        Assert.Equal(new Vector4(.5f, .1f, .2f, 1), pixels.Average());
        var image = pixels.ToImage("frame");
        Assert.Equal((2, 1, ImagePixelFormat.Rgba8, "frame"), (image.Width, image.Height, image.PixelFormat, image.Name));
        Assert.Equal(pixels.Data, RenderedImage.Decode(pixels.EncodePng()).Rgba);
        Assert.Throws<ArgumentException>(() => new FramePixels(2, 2, ImagePixelFormat.Rgba8, new byte[4]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FramePixels(1, 1, ImagePixelFormat.R8, new byte[1]));
        Assert.Throws<ArgumentOutOfRangeException>(() => pixels.GetPixel(2, 0));
    }
}
