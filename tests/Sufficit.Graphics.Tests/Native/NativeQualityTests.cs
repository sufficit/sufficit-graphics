using Sufficit.Graphics.WebGpu;
using Sufficit.Graphics.WebGpu.Native;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

/// <summary>
/// C23 on the GPU: the half-precision scene module compiles and draws close to the full-precision one, and a scene rendered
/// below the output size (dynamic resolution, header words 43 and 44) is scaled up by the output pass. C25: the four-tap
/// local-shadow filter draws close to the 16-tap one.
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
        var changes = new List<RenderScaleChangedEventArgs>();
        renderer.RenderScaleChanged += changes.Add;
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
        renderer.Render(160, 120);
        renderer.Render(100, 80);
        Assert.Equal(new RenderScaleChangedEventArgs[]
        {
            new(160, 120, 160, 120, 1, RenderScaleChangeReason.Initial),
            new(80, 60, 160, 120, 1, RenderScaleChangeReason.DynamicResolution),
            new(160, 120, 160, 120, 1, RenderScaleChangeReason.DynamicResolution),
            new(100, 80, 100, 80, 1, RenderScaleChangeReason.Resize),
        }, changes);
        Assert.Empty(renderer.Diagnostics);
    }

    [SkippableFact]
    public void TheFourTapLocalShadowFilterDrawsCloseToSixteenTaps()
    {
        // C25: the mobile filter compiles on the device and keeps the spot and point-light shadows where they were.
        using var four = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1, LocalShadowTaps = 4 });
        using var sixteen = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1 });
        Assert.Equal(4, four.Quality.LocalShadowTaps);
        Assert.Equal(16, sixteen.Quality.LocalShadowTaps);
        foreach (var r in new[] { four, sixteen })
        {
            // A spot light beside a crate: the crate's shadow and penumbra fill much of the frame.
            var scene = WebGpuSpotShadowTests.Lamps((new(2.5f, 3, 0), 60));
            scene.Nodes.First(n => n.Name == "crate").Translation = new(1, .5f, 0);
            r.Load(scene);
            (r.Camera.Target, r.Camera.Radius, r.Camera.Beta) = (new(.5f, 0, 0), 5, .6f);
            r.Lighting.AmbientOcclusion = 0;
            r.Lighting.EnvironmentIntensity = .1f;
        }
        var (a, b) = (four.Render(200, 150), sixteen.Render(200, 150));
        sixteen.Lighting.SpotShadows = 0;
        var unshadowed = sixteen.Render(200, 150);
        var filter = a.Compare(b);
        var shadows = b.Compare(unshadowed);
        output.WriteLine($"4 taps against 16: mean {filter.MeanDifference:0.000}, {filter.OffShare:P2} off; local shadows themselves: mean {shadows.MeanDifference:0.000}");
        Assert.True(filter.MeanDifference > 0, "the filters differ");
        Assert.True(filter.MeanDifference < shadows.MeanDifference / 4, $"{filter} against {shadows}");
        Assert.Empty(four.Diagnostics);
    }
}
