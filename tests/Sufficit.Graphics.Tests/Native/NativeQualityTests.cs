using Sufficit.Graphics.WebGpu;
using Sufficit.Graphics.WebGpu.Native;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

/// <summary>
/// C23 on the GPU: the half-precision scene module compiles and draws close to the full-precision one, and a scene rendered
/// below the output size (dynamic resolution, header words 43 and 44) is scaled up by the output pass.
/// </summary>
[Trait(TestCategory.Name, TestCategory.Gpu)]
[Collection(GpuCollection.Name)]
public class NativeQualityTests(ITestOutputHelper output)
{
    [SkippableFact]
    public void HalfPrecisionDrawsCloseToFullPrecision()
    {
        using var half = NativeGpu.Create(output, new NativeRendererOptions { HalfPrecision = true });
        Skip.IfNot(half.HalfPrecision, $"{half.Adapter} has no shader-f16.");
        Assert.True(half.Quality.HalfPrecision);
        using var full = NativeGpu.Create(output);
        Assert.False(full.HalfPrecision);
        half.Load(TestScenes.Everything());
        full.Load(TestScenes.Everything());
        var comparison = half.Render(160, 120).Compare(full.Render(160, 120));
        output.WriteLine($"f16 against f32: mean {comparison.MeanDifference:0.000}, {comparison.OffShare:P2} off");
        Assert.True(comparison.MeanDifference < .5, $"mean difference {comparison.MeanDifference}");
        Assert.Empty(half.Diagnostics);
    }

    [SkippableFact]
    public void AReducedRenderSizeIsScaledUpToTheOutput()
    {
        using var renderer = NativeGpu.Create(output);
        renderer.Load(TestScenes.Everything());
        var exact = renderer.Render(160, 120);
        renderer.RenderScale = .5f;
        var scaled = renderer.Render(160, 120);
        Assert.Equal((160, 120), (scaled.Width, scaled.Height));
        var comparison = scaled.Compare(exact);
        output.WriteLine($"half resolution against full: mean {comparison.MeanDifference:0.000}, {comparison.OffShare:P2} off");
        // Same picture, softer: not black, not shifted.
        Assert.True(comparison.MeanDifference is > 0 and < 12, $"mean difference {comparison.MeanDifference}");
        // Back at full resolution the frame is exact again.
        renderer.RenderScale = 1;
        Assert.Equal(exact.Rgba, renderer.Render(160, 120).Rgba);
        Assert.Empty(renderer.Diagnostics);
    }
}
