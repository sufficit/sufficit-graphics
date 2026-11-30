using Sufficit.Graphics.WebGpu;
using Sufficit.Graphics.WebGpu.Native;

namespace Sufficit.Graphics.Tests;

// C18 leftover: textures larger than the device's maxTextureDimension2D are halved (or replaced) by a C# decision.
public class TextureSizeLimitTests
{
    [Theory]
    [InlineData(16384, 4096, 8192, 8192, 2048)]
    [InlineData(9000, 3, 8192, 4500, 1)]
    [InlineData(20000, 20000, 8192, 5000, 5000)]
    [InlineData(4096, 4096, 8192, 4096, 4096)]
    public void ImagesAreHalvedUntilBothSidesFit(int width, int height, int limit, int expectedWidth, int expectedHeight) =>
        Assert.Equal((expectedWidth, expectedHeight), TextureSizeLimit.Fit(width, height, limit));

    [Fact]
    public void AnOversizedImageIsDecodedSmallerAndReportedOnce()
    {
        var png = PngHeader(16384, 64);
        var (data, mime, width, height) = TextureSizeLimit.Plan(3, png, "image/png", 8192, WebGpuDiagnosticSource.Native, out var diagnostic);
        Assert.Equal((8192, 32, "image/png"), (width, height, mime));
        Assert.True(data.Span.SequenceEqual(png));
        Assert.NotNull(diagnostic);
        Assert.Equal((WebGpuDiagnosticCode.TextureTooLarge, WebGpuDiagnosticSeverity.Warning, 3), (diagnostic.Code, diagnostic.Severity, diagnostic.ResourceId));
        Assert.Contains("16384×64", diagnostic.Message);
        Assert.Contains("8192×32", diagnostic.Message);
    }

    [Fact]
    public void ImagesWithinTheLimitAreUntouched()
    {
        var png = PngHeader(8192, 8192);
        var (data, _, width, height) = TextureSizeLimit.Plan(0, png, "image/png", 8192, WebGpuDiagnosticSource.Browser, out var diagnostic);
        Assert.Equal((0, 0), (width, height));
        Assert.Null(diagnostic);
        Assert.True(data.Span.SequenceEqual(png));
    }

    [Fact]
    public void AnOversizedKtx2IsReplacedByAWhiteTexel()
    {
        var ktx2 = new byte[64];
        new byte[] { 0xAB, (byte)'K', (byte)'T', (byte)'X', (byte)' ', (byte)'2', (byte)'0', 0xBB }.CopyTo(ktx2, 0);
        BitConverter.GetBytes(16384u).CopyTo(ktx2, 20);
        BitConverter.GetBytes(16384u).CopyTo(ktx2, 24);
        var (data, mime, _, _) = TextureSizeLimit.Plan(1, ktx2, "image/ktx2", 8192, WebGpuDiagnosticSource.Browser, out var diagnostic);
        Assert.Equal("image/png", mime);
        Assert.True(data.Span.SequenceEqual(TextureSizeLimit.WhitePng.Span));
        var (w, h, white) = TextureDecoder.Decode(data.Span);
        Assert.Equal((1, 1), (w, h));
        Assert.Equal(new byte[] { 255, 255, 255, 255 }, white);
        Assert.Equal(WebGpuDiagnosticCode.TextureTooLarge, diagnostic?.Code);
        Assert.Equal(4, TextureFootprint.Bytes(ktx2, "image/ktx2", 8192));
    }

    [Fact]
    public void TheMemoryEstimateCountsTheUploadedSize() =>
        Assert.Equal(TextureFootprint.MipChain(8192, 32, 0, 4), TextureFootprint.Bytes(PngHeader(16384, 64), "image/png", 8192));

    [Fact]
    public void HalvingAveragesTwoByTwoBlocks()
    {
        // Rows of three pixels; the third column is dropped (sides round down).
        byte[] rgba = [0, 0, 0, 255, 100, 100, 100, 255, 7, 7, 7, 7, 100, 100, 100, 255, 200, 200, 200, 255, 7, 7, 7, 7];
        var (width, height, output) = ImageHalving.Halve(3, 2, rgba);
        Assert.Equal((1, 1), (width, height));
        Assert.Equal(new byte[] { 100, 100, 100, 255 }, output);
    }

    // Only the signature and IHDR: enough for the header reader.
    private static byte[] PngHeader(int width, int height)
    {
        var png = new byte[33];
        new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R' }.CopyTo(png, 0);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(16), width);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(20), height);
        return png;
    }
}
