using Sufficit.Graphics.WebGpu;
using Sufficit.Graphics.WebGpu.Native;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

// C20 on the GPU: toggling shadows at runtime releases and reallocates the arrays without validation errors, the estimate
// follows, and the image comes back the same.
[Trait(TestCategory.Name, TestCategory.Gpu)]
[Collection(GpuCollection.Name)]
public class NativeShadowResidencyTests(ITestOutputHelper output)
{
    [SkippableFact]
    public void TogglingShadowsAtRuntimeReleasesAndRestoresTheArrays()
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1, ShadowMapSize = 1024 });
        renderer.Load(TestScenes.Everything());
        (renderer.Camera.Radius, renderer.Camera.Beta) = (9, 1.15f);
        var before = renderer.Render(192, 128, 0);
        var on = renderer.Memory.ShadowMaps;
        // Cascades (sun), one spot light, one point light and the glass's tint layers.
        Assert.True(on > 1024L * 1024 * FrameBuilder.MaxCascades * 2 + 1024L * 1024 * 4 * 4, $"{on}");

        renderer.Lighting.Shadows = false;
        var off = renderer.Render(192, 128, 0);
        Assert.Equal(0, renderer.Memory.ShadowMaps);
        output.WriteLine($"without shadows: {before.Compare(off)}");
        Assert.True(before.Compare(off).MeanDifference > .1, "shadows should change the image");
        // Several toggles in a row, including frames that only release one kind.
        renderer.Lighting.Shadows = true;
        renderer.Render(192, 128, 0);
        renderer.Lighting.SpotShadows = 0;
        renderer.Lighting.TransmissiveShadows = false;
        renderer.Render(192, 128, 0);
        Assert.True(renderer.Memory.ShadowMaps < on);
        renderer.Lighting.SpotShadows = 4;
        renderer.Lighting.TransmissiveShadows = true;
        var after = renderer.Render(192, 128, 0);
        Assert.Equal(on, renderer.Memory.ShadowMaps);
        var comparison = before.Compare(after);
        output.WriteLine($"on {on / 1048576.0:0.0} MiB, after toggling: mean {comparison.MeanDifference:0.000}");
        Assert.True(comparison.MeanDifference < .05, $"{comparison}");
        Assert.Empty(renderer.Diagnostics);
    }
}
