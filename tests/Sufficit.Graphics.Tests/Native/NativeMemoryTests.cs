using Sufficit.Graphics.WebGpu;
using Sufficit.Graphics.WebGpu.Native;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

// C18 T5 on the GPU: the native renderer reports the same estimate as the browser, sized by its last frame.
[Trait(TestCategory.Name, TestCategory.Gpu)]
[Collection(GpuCollection.Name)]
public class NativeMemoryTests(ITestOutputHelper output)
{
    [SkippableFact]
    public void TheEstimateFollowsTheFrameSizeAndTheEnvironment()
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1, ShadowMapSize = 1024 });
        renderer.Load(TestScenes.Everything());
        renderer.Render(96, 64, .1);
        var memory = renderer.Memory;
        output.WriteLine(memory.ToString());
        // The default ambient occlusion runs at full resolution on a desktop adapter (lavapipe, WARP, Metal).
        Assert.Equal(GpuMemoryEstimator.RenderTargets(96, 64, 1, occlusionScale: 1), memory.RenderTargets);
        Assert.Equal(GpuMemoryEstimator.EnvironmentBytes(EnvironmentUpload.Prepare(renderer.Lighting.Environment!)), memory.Environment);
        Assert.True(memory.Meshes > 0 && memory.Buffers > 0 && memory.ShadowMaps > 1024L * 1024 * 4 * 2);
        renderer.Render(192, 128, .1);
        Assert.True(renderer.Memory.RenderTargets > 3 * memory.RenderTargets);
        renderer.SetEnvironment(null);
        Assert.Equal(GpuMemoryEstimator.NoEnvironmentBytes, renderer.Memory.Environment);
        Assert.Empty(renderer.Diagnostics);
    }
}
