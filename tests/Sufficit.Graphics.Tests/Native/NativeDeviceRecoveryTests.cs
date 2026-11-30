using Sufficit.Graphics.WebGpu;
using Sufficit.Graphics.WebGpu.Native;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

// C18 T2 on the GPU: a destroyed device is recreated, every resource is uploaded again and the image comes back.
[Trait(TestCategory.Name, TestCategory.Gpu)]
[Collection(GpuCollection.Name)]
public class NativeDeviceRecoveryTests(ITestOutputHelper output)
{
    [SkippableFact]
    public void ALostDeviceIsRecreatedAndTheImageComesBack()
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1, ShadowMapSize = 512, GpuTiming = true });
        renderer.Load(TestScenes.Everything());
        var before = renderer.Render(160, 120);
        renderer.LoseDevice();
        // Dawn reports the loss on its event thread.
        for (var wait = 0; wait < 100 && !renderer.DeviceLost; wait++) Thread.Sleep(20);
        Assert.True(renderer.DeviceLost);
        var after = renderer.Render(160, 120);
        Assert.False(renderer.DeviceLost);
        var comparison = after.Compare(before);
        output.WriteLine($"after recovery: {comparison}");
        foreach (var d in renderer.Diagnostics) output.WriteLine(d.ToString());
        Assert.True(comparison.MeanDifference < .5, comparison.ToString());
        var codes = renderer.Diagnostics.Select(d => d.Code).ToList();
        Assert.Equal([WebGpuDiagnosticCode.DeviceLost, WebGpuDiagnosticCode.DeviceRecovering, WebGpuDiagnosticCode.DeviceRestored], codes);
        // The recreated device keeps working, timestamps included.
        renderer.Render(160, 120);
        Assert.True(renderer.GpuTimingSupported);
        Assert.Equal(3, renderer.Diagnostics.Count);
    }
}
