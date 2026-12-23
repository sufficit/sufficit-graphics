using Sufficit.Graphics.Viewer;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

// A device lost while the scene is still uploading: the new device must receive every resource, from the first id.
public class DeviceRecoveryUploadTests
{
    [Fact]
    public async Task ALossDuringAnUploadSendsEverythingToTheNewDevice()
    {
        var executor = new LosingExecutorChannel();
        await using var renderer = WebGpuRenderer.Create(executor);
        var load = renderer.LoadAsync(GlassDemo.Create());
        Assert.False(load.IsCompleted);

        renderer.FrameCallbacks.OnDiagnostic("device-lost", "Device was destroyed.", "unknown");
        Assert.Empty(await renderer.FrameCallbacks.OnFrame(0.016, 640, 440));
        await UntilAsync(() => executor.Devices.Count == 2);
        executor.Release();
        await load;

        await DrawnAsync(renderer);
        AssertComplete(executor);
    }

    [Fact]
    public async Task ALossOfTheNewDeviceDuringTheRecoveryIsRecoveredToo()
    {
        var executor = new LosingExecutorChannel();
        executor.Release();
        await using var renderer = WebGpuRenderer.Create(executor);
        await renderer.LoadAsync(GlassDemo.Create());
        executor.Recovering = device =>
        {
            if (device == 1) renderer.FrameCallbacks.OnDiagnostic("device-lost", "Device was destroyed.", "unknown");
        };

        renderer.FrameCallbacks.OnDiagnostic("device-lost", "Device was destroyed.", "unknown");
        await UntilAsync(() => executor.Devices.Count == 3);
        await DrawnAsync(renderer);
        AssertComplete(executor);
    }

    private static void AssertComplete(LosingExecutorChannel executor)
    {
        var (materials, meshes) = executor.Devices[^1];
        Assert.NotEmpty(materials);
        Assert.NotEmpty(meshes);
        Assert.Equal(Enumerable.Range(0, materials.Count), materials.Order());
        Assert.Equal(Enumerable.Range(0, meshes.Count), meshes.Order());
    }

    private static async Task DrawnAsync(WebGpuRenderer renderer)
    {
        for (var i = 0; i < 200; i++)
        {
            if ((await renderer.FrameCallbacks.OnFrame(0.016, 640, 440, full: true)).Length > 0) return;
            await Task.Delay(25);
        }
        Assert.Fail("No frame was built after the recovery.");
    }

    private static async Task UntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++) await Task.Delay(25);
        Assert.True(condition());
    }
}
