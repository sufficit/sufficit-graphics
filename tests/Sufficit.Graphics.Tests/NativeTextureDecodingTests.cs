using System.Text.RegularExpressions;
using Sdcb.SimdCodecs.Abstractions;
using Sdcb.SimdCodecs.Webp;
using StbImageSharp;
using Sufficit.Graphics.WebGpu;
using Sufficit.Graphics.WebGpu.Native;
using Sufficit.Graphics.WebGpu.Native.Ktx2;

namespace Sufficit.Graphics.Tests;

/// <summary>
/// C13c7: texture formats the native executor decodes without a GPU: WebP through the managed decoder and KTX2 through the
/// Basis transcoder (WASI build in Wasmtime). The KTX2 cases need the Khronos ChronographWatch sample
/// (tests/samples/fetch-samples.sh) and skip without it.
/// </summary>
public class NativeTextureDecodingTests
{
    private static string Root()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Sufficit.Graphics.slnx"))) return dir.FullName;
        throw new InvalidOperationException("Repository root not found.");
    }

    private static byte[] Gradient(int width, int height)
    {
        var rgba = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var i = (y * width + x) * 4;
                (rgba[i], rgba[i + 1], rgba[i + 2], rgba[i + 3]) = ((byte)(x * 255 / (width - 1)), (byte)(y * 255 / (height - 1)), 77, (byte)(x % 2 == 0 ? 255 : 128));
            }
        return rgba;
    }

    [Fact]
    public void LosslessWebpDecodesExactlyWithAlpha()
    {
        var rgba = Gradient(37, 21);
        var webp = WebpEncoder.EncodeLossless(rgba, 37, 21, PixelFormat.Rgba32, new WebpLosslessEncodeOptions { Exact = true }, 37 * 4);
        Assert.True(TextureDecoder.IsWebp(webp));
        var (width, height, decoded) = TextureDecoder.Decode(webp);
        Assert.Equal((37, 21), (width, height));
        Assert.Equal(rgba, decoded);
    }

    [Fact]
    public void LossyWebpStaysCloseAndPngStillGoesThroughStb()
    {
        var rgba = Gradient(64, 48);
        for (var i = 3; i < rgba.Length; i += 4) rgba[i] = 255;
        var lossy = TextureDecoder.Decode(WebpEncoder.EncodeLossy(rgba, 64, 48, PixelFormat.Rgba32, new WebpLossyEncodeOptions(), 64 * 4));
        Assert.Equal((64, 48), (lossy.Width, lossy.Height));
        Assert.InRange(new RenderedImage(64, 48, lossy.Rgba).Compare(new RenderedImage(64, 48, rgba)).MeanDifference, 0, 3);
        var png = PngEncoder.Encode(64, 48, rgba);
        Assert.False(TextureDecoder.IsWebp(png));
        Assert.Equal(rgba, TextureDecoder.Decode(png).Rgba);
    }

    [Fact]
    public void NativeTranscoderIsPinnedToTheBrowserCommitAndNotCommitted()
    {
        var root = Root();
        var browser = File.ReadAllText(Path.Combine(root, "src", "Sufficit.Graphics.WebGpu", "Sufficit.Graphics.WebGpu.csproj"));
        var native = File.ReadAllText(Path.Combine(root, "src", "Sufficit.Graphics.WebGpu.Native.Ktx2", "Sufficit.Graphics.WebGpu.Native.Ktx2.csproj"));
        string Commit(string project) => Regex.Match(project, "<BasisCommit>([0-9a-f]{40})</BasisCommit>").Groups[1].Value;
        Assert.Equal(Commit(browser), Commit(native));
        Assert.Matches("<BasisSha256>[0-9a-f]{64}</BasisSha256>", native);
        Assert.Contains("VerifyFileHash", native);
        Assert.Equal(Regex.Match(browser, "<BasisVersion>(.+)</BasisVersion>").Groups[1].Value, BasisKtx2Transcoder.Version);
        var notices = File.ReadAllText(Path.Combine(root, "THIRD-PARTY-NOTICES.md"));
        Assert.Contains("basisu_transcoder_module_st.wasm", notices);
        Assert.Contains("src/Sufficit.Graphics.WebGpu.Native.Ktx2/basis/", File.ReadAllText(Path.Combine(root, ".gitignore")));
    }

    [Fact]
    public void RejectsBytesThatAreNotKtx2()
    {
        using var transcoder = new BasisKtx2Transcoder();
        Assert.Throws<InvalidDataException>(() => transcoder.Transcode(new byte[64], []));
    }

    [SkippableTheory]
    [InlineData("dgg_basecolor", false)] // ETC1S (BasisLZ), sRGB, 512x256
    [InlineData("carbonfiber_normal", true)] // UASTC with Zstandard, linear, 256x256
    public void TranscodesEveryLevelToRgbaAndToBc7(string name, bool uastc)
    {
        var ktx2 = File.ReadAllBytes(SampleAssets.Require("khronos", "ChronographWatch", "glTF-KTX-BasisU", name + ".ktx2"));
        var reference = Directory.GetFiles(Path.GetDirectoryName(SampleAssets.Require("khronos", "ChronographWatch", "glTF", "ChronographWatch.gltf"))!, name + ".*")
            .Single(f => f.EndsWith(".png", StringComparison.Ordinal) || f.EndsWith(".jpg", StringComparison.Ordinal));
        using var transcoder = new BasisKtx2Transcoder();

        var rgba = transcoder.Transcode(ktx2, []);
        Assert.Equal(-1, rgba.Target);
        var levels = (int)Math.Log2(Math.Max(rgba.Width, rgba.Height)) + 1;
        Assert.Equal(levels, rgba.Levels.Count);
        for (var level = 0; level < levels; level++)
            Assert.Equal(Math.Max(1, rgba.Width >> level) * Math.Max(1, rgba.Height >> level) * 4, rgba.Levels[level].Length);
        // The transcoded base level matches the PNG/JPEG the KTX2 file was encoded from.
        var source = ImageResult.FromMemory(File.ReadAllBytes(reference), ColorComponents.RedGreenBlueAlpha);
        Assert.Equal((source.Width, source.Height), (rgba.Width, rgba.Height));
        var difference = new RenderedImage(rgba.Width, rgba.Height, rgba.Levels[0]).Compare(new RenderedImage(source.Width, source.Height, source.Data));
        Assert.InRange(difference.MeanDifference, 0, uastc ? 3 : 6);

        // The first supported block format of the C# table wins: BC7 in 16-byte 4x4 blocks.
        var bc7 = CompressedTextureFormat.Preferred[0];
        var blocks = transcoder.Transcode(ktx2, [bc7.Basis, CompressedTextureFormat.Preferred[1].Basis]);
        Assert.Equal(0, blocks.Target);
        Assert.Equal(levels, blocks.Levels.Count);
        for (var level = 0; level < levels; level++)
            Assert.Equal((Math.Max(1, blocks.Width >> level) + 3) / 4 * ((Math.Max(1, blocks.Height >> level) + 3) / 4) * bc7.BlockBytes, blocks.Levels[level].Length);
    }
}
