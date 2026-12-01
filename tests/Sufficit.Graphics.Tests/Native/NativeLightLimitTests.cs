using Sufficit.Graphics.WebGpu;
using Sufficit.Graphics.WebGpu.Native;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

/// <summary>
/// C25 on the GPU: a per-pixel light limit shades the plaza close to every light, and a limit no cluster reaches draws the
/// same image as no limit.
/// </summary>
[Trait(TestCategory.Name, TestCategory.Gpu)]
[Collection(GpuCollection.Name)]
public class NativeLightLimitTests(ITestOutputHelper output)
{
    [SkippableFact]
    public void FourLightsPerPixelShadeCloseToEveryLight()
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1 });
        renderer.Load(WebGpuClusterTests.Plaza(8, spots: 3));
        (renderer.Camera.Radius, renderer.Camera.Beta) = (20, .9f);
        renderer.Lighting.AmbientOcclusion = 0;
        var every = renderer.Render(240, 160, 0);
        renderer.Lighting.MaxLightsPerPixel = LightClusters.MaxPerCluster - 1;
        Assert.Equal(every.Rgba, renderer.Render(240, 160, 0).Rgba);
        renderer.Lighting.MaxLightsPerPixel = 4;
        var four = renderer.Render(240, 160, 0);
        renderer.Lighting.MaxLightsPerPixel = 1;
        var one = renderer.Render(240, 160, 0);
        var (fourDiff, oneDiff) = (four.Compare(every), one.Compare(every));
        output.WriteLine($"4 lights per pixel against all: {fourDiff}; 1 light: {oneDiff}");
        Assert.True(fourDiff.MeanDifference > 0, "some cluster lists more than four lights");
        Assert.True(fourDiff.MeanDifference < oneDiff.MeanDifference, $"{fourDiff} against {oneDiff}");
        Assert.True(fourDiff.MeanDifference < 1.5, $"{fourDiff}");
        Assert.Empty(renderer.Diagnostics);
    }
}
