using Sufficit.Graphics.WebGpu;
using Sufficit.Graphics.WebGpu.Native;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

// C18 T3 on the GPU: timestamp queries per pass through the native executor, or null figures without the feature.
[Trait(TestCategory.Name, TestCategory.Gpu)]
[Collection(GpuCollection.Name)]
public class NativeTimingTests(ITestOutputHelper output)
{
    [SkippableFact]
    public void EveryPassKindOfAFrameIsTimed()
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1, ShadowMapSize = 512, GpuTiming = true });
        renderer.Load(TestScenes.Everything());
        // Every pass kind runs in every frame: without caching, the static scene's shadow maps are drawn each time (C25).
        renderer.Lighting.ShadowMapCaching = false;
        for (var i = 0; i < 3; i++) renderer.Render(160, 120, .1);
        // Readbacks complete on WebGPUSharp's event thread shortly after the GPU finishes.
        for (var wait = 0; wait < 100 && renderer.GpuTimingSupported && renderer.GpuMs is null; wait++) Thread.Sleep(20);
        output.WriteLine($"timestamp-query: {renderer.GpuTimingSupported}");
        if (!renderer.GpuTimingSupported)
        {
            Assert.Null(renderer.GpuMs);
            Assert.Empty(renderer.Passes);
            return;
        }
        // The other frames' readbacks may still land on the event thread between two reads (a failure under heavy load,
        // 2026-11-30): read once the figures stop changing.
        var passes = renderer.Passes;
        for (var settle = 0; settle < 50; settle++)
        {
            Thread.Sleep(20);
            var again = renderer.Passes;
            if (again.SequenceEqual(passes)) break;
            passes = again;
        }
        foreach (var pass in passes) output.WriteLine(pass.ToString());
        output.WriteLine($"GPU {renderer.GpuMs:0.000} ms");
        Assert.NotNull(renderer.GpuMs);
        Assert.True(renderer.GpuMs > 0);
        var kinds = passes.Select(p => p.Kind).ToList();
        Assert.Contains(RenderPassKind.CascadeShadow, kinds);
        Assert.Contains(RenderPassKind.Opaque, kinds);
        Assert.Contains(RenderPassKind.Bloom, kinds);
        Assert.Contains(RenderPassKind.Output, kinds);
        Assert.Equal(renderer.GpuMs!.Value, passes.Sum(p => p.Ms), 6);
        Assert.Empty(renderer.Diagnostics);
    }

    [SkippableFact]
    public void WithoutTheOptionNothingIsMeasured()
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1, ShadowMapSize = 512 });
        renderer.Load(TestScenes.Box());
        renderer.Render(64, 64);
        Assert.False(renderer.GpuTimingSupported);
        Assert.Null(renderer.GpuMs);
        Assert.Empty(renderer.Diagnostics);
    }
}
