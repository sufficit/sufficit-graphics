using Sufficit.Graphics.Formats.Gltf;
using Sufficit.Graphics.WebGpu.Native;
using Sufficit.Graphics.WebGpu.Native.Ktx2;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

/// <summary>
/// C13c7 on the GPU: the Khronos ChronographWatch drawn with its KTX2 and WebP textures matches the same model with
/// PNG/JPEG textures. Needs the sample (tests/samples/fetch-samples.sh) and an adapter; passes without rendering when
/// there is no adapter.
/// </summary>
public class NativeTextureRenderTests(ITestOutputHelper output)
{
    [SkippableTheory]
    [InlineData("glTF-KTX-BasisU", 1.0, false)]
    [InlineData("glTF-KTX-BasisU", 1.0, true)]
    [InlineData("glTF-WEBP", 0.5, false)]
    public void CompressedVariantsMatchThePngVariant(string variant, double tolerance, bool rgbaOnly)
    {
        var reference = SampleAssets.Require("khronos", "ChronographWatch", "glTF", "ChronographWatch.gltf");
        var model = SampleAssets.Require("khronos", "ChronographWatch", variant, "ChronographWatch.gltf");
        // BC7 where the adapter has it (RADV, lavapipe, Direct3D 12, Apple silicon), and the RGBA8 path a device without
        // block formats takes.
        var options = new NativeRendererOptions().UseKtx2();
        if (rgbaOnly) options.Ktx2Transcoder = new RgbaOnlyKtx2Transcoder(options.Ktx2Transcoder!);
        if (!NativeRenderer.TryCreate(out var created, out var reason, options))
        {
            output.WriteLine($"Skipped: {reason}");
            return;
        }
        using var renderer = created!;
        output.WriteLine(renderer.Adapter);
        RenderedImage Draw(string path)
        {
            renderer.Load(GltfReader.Load(path));
            return renderer.Render(320, 220);
        }
        var expected = Draw(reference);
        var actual = Draw(model);
        Assert.Empty(renderer.Messages);
        var result = actual.Compare(expected);
        output.WriteLine($"{variant}{(rgbaOnly ? " (RGBA8)" : "")}: mean {result.MeanDifference:0.00}, off {result.OffShare:P2}");
        Assert.InRange(result.MeanDifference, 0, tolerance);
    }

    [Fact]
    public void WithoutATranscoderKtx2IsDrawnWhiteAndNamesThePackage()
    {
        var path = Path.Combine(SampleAssets.Root, "khronos", "ChronographWatch", "glTF-KTX-BasisU", "ChronographWatch.gltf");
        if (!File.Exists(path) || !NativeRenderer.TryCreate(out var created, out _)) return;
        using var renderer = created!;
        renderer.Load(GltfReader.Load(path));
        renderer.Render(64, 44);
        Assert.Contains(renderer.Messages, m => m.Contains("Sufficit.Graphics.WebGpu.Native.Ktx2", StringComparison.Ordinal));
    }
}
