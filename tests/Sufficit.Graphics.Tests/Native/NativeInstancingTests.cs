using Sufficit.Graphics.WebGpu.Native;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

// C20 V1 on the GPU: a node's instances render exactly like one node per instance.
[Trait(TestCategory.Name, TestCategory.Gpu)]
[Collection(GpuCollection.Name)]
public class NativeInstancingTests(ITestOutputHelper output)
{
    private RenderedImage Render(Scene scene)
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1 });
        renderer.Load(scene, frameCamera: false);
        (renderer.Camera.Radius, renderer.Camera.Beta, renderer.Camera.Target) = (30, 1.1f, new(0, 1, 0));
        var image = renderer.Render(128, 96, 0);
        Assert.Empty(renderer.Diagnostics);
        return image;
    }

    [SkippableFact]
    public void InstancesRenderLikeOneNodePerInstance()
    {
        var nodes = Render(InstancedScenes.Nodes(36));
        var instances = Render(InstancedScenes.Instances(36));
        var comparison = nodes.Compare(instances);
        output.WriteLine($"{comparison}");
        Assert.True(comparison.MeanDifference < .01, $"{comparison}");
        Assert.True(instances.Rgba.Where((_, i) => i % 4 == 3).Count(a => a > 0) > 1000);
    }
}
