using Sufficit.Graphics.Formats.Gltf;
using Sufficit.Graphics.WebGpu.Native;
using Sufficit.Graphics.WebGpu.Native.Ktx2;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

/// <summary>
/// C13c7 on the GPU: the Khronos ChronographWatch drawn with its KTX2 and WebP textures matches the same model with
/// PNG/JPEG textures. Needs the sample (tests/samples/fetch-samples.sh) and an adapter; skipped without them (see
/// NativeGpu).
/// </summary>
[Trait(TestCategory.Name, TestCategory.Gpu)]
[Trait(TestCategory.Name, TestCategory.Samples)]
[Collection(GpuCollection.Name)]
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
        using var basis = new BasisKtx2Transcoder();
        if (rgbaOnly) options.Ktx2Transcoder = new RgbaOnlyKtx2Transcoder(basis);
        using var renderer = NativeGpu.Create(output, options);
        RenderedImage Draw(string path)
        {
            renderer.Load(GltfReader.Load(path));
            return renderer.Render(320, 220);
        }
        var expected = Draw(reference);
        var actual = Draw(model);
        Assert.Empty(NativeGpu.Problems(renderer));
        var result = actual.Compare(expected);
        output.WriteLine($"{variant}{(rgbaOnly ? " (RGBA8)" : "")}: mean {result.MeanDifference:0.00}, off {result.OffShare:P2}");
        Assert.InRange(result.MeanDifference, 0, tolerance);
    }

    [SkippableFact]
    public void WithoutATranscoderKtx2IsDrawnWhiteAndNamesThePackage()
    {
        var path = SampleAssets.Require("khronos", "ChronographWatch", "glTF-KTX-BasisU", "ChronographWatch.gltf");
        using var renderer = NativeGpu.Create(output);
        renderer.Load(GltfReader.Load(path));
        renderer.Render(64, 44);
        Assert.Contains(renderer.Messages, m => m.Contains("Sufficit.Graphics.WebGpu.Native.Ktx2", StringComparison.Ordinal));
    }
}
