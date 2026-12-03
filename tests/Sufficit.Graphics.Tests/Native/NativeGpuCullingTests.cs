using Sufficit.Graphics.Viewer;
using Sufficit.Graphics.WebGpu;
using Sufficit.Graphics.WebGpu.Native;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

// C29 on the GPU: a meadow culled by the compute pass (indirect draws) renders like the CPU path, which culls and batches
// every instance in C#; with the culling pass unavailable the renderer falls back to the CPU path.
[Trait(TestCategory.Name, TestCategory.Gpu)]
[Collection(GpuCollection.Name)]
public class NativeGpuCullingTests(ITestOutputHelper output)
{
    private RenderedImage Render(bool gpu, int frames, out NativeRenderer used, float wind = 0, int count = 6000)
    {
        var scene = MeadowDemo.Create(count);
        scene.Weather.Wind.Speed = wind;
        used = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1, GpuCulling = gpu, GpuTiming = true });
        used.Load(scene, frameCamera: false);
        // Above the meadow's edge, looking across it: grass in the fade band and beyond the draw distance, and outside the view.
        (used.Camera.Target, used.Camera.Radius, used.Camera.Beta, used.Camera.Alpha, used.Camera.Far) = (new(0, 0, 0), 30, 1.2f, 1.9f, 400);
        RenderedImage image = null!;
        for (var i = 0; i < frames; i++) image = used.Render(160, 112, 1 / 60.0);
        Assert.Empty(used.Diagnostics);
        return image;
    }

    [SkippableFact]
    public void TheCullingPassDrawsWhatTheCpuPathDraws()
    {
        var cpu = Render(gpu: false, frames: 2, out var cpuRenderer);
        using (cpuRenderer)
        {
            Assert.Equal(0, cpuRenderer.GpuCulledInstances);
            Assert.False(cpuRenderer.Quality.GpuCulling);
        }
        var gpuImage = Render(gpu: true, frames: 2, out var gpuRenderer);
        using (gpuRenderer)
        {
            Skip.IfNot(gpuRenderer.GpuCulling, "The adapter has no indirect-first-instance.");
            Assert.Equal(6000, gpuRenderer.GpuCulledInstances);                     // the grass; the 7 trees stay on the CPU
            if (gpuRenderer.GpuTimingSupported)
            {
                // Output readback may finish before the timing callback on the WebGPU event thread.
                IReadOnlyList<PassTiming> observed = [];
                var received = SpinWait.SpinUntil(() =>
                {
                    observed = gpuRenderer.Passes;
                    return observed.Any(pass => pass.Kind == RenderPassKind.Culling);
                }, TimeSpan.FromSeconds(2));
                Assert.True(received, $"No Culling timestamp within two seconds. Last reported passes: [{string.Join(", ", observed)}].");
            }
        }
        if (Environment.GetEnvironmentVariable("SG_CULL_SHOTS") is { Length: > 0 } shots) { cpu.SavePng(Path.Combine(shots, "cpu.png")); gpuImage.SavePng(Path.Combine(shots, "gpu.png")); }
        var comparison = cpu.Compare(gpuImage);
        output.WriteLine($"{comparison}");
        Assert.True(comparison.MeanDifference < .02, $"{comparison}");
        Assert.True(comparison.OffShare < .0005, $"{comparison}");
    }

    [SkippableFact]
    public void WindAndFadeMatchToo()
    {
        var cpu = Render(gpu: false, frames: 3, out var cpuRenderer, wind: 6, count: 40000);
        cpuRenderer.Dispose();
        var gpuImage = Render(gpu: true, frames: 3, out var gpuRenderer, wind: 6, count: 40000);
        using (gpuRenderer) Skip.IfNot(gpuRenderer.GpuCulling, "The adapter has no indirect-first-instance.");
        if (Environment.GetEnvironmentVariable("SG_CULL_SHOTS") is { Length: > 0 } shots) { cpu.SavePng(Path.Combine(shots, "cpu-wind.png")); gpuImage.SavePng(Path.Combine(shots, "gpu-wind.png")); }
        var comparison = cpu.Compare(gpuImage);
        output.WriteLine($"{comparison}");
        Assert.True(comparison.MeanDifference < .2, $"{comparison}");
    }
}
