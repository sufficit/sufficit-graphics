using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

// C18 T2: the bounded back-off and the wording of each recovery step, shared by both renderers.
public class DeviceRecoveryTests
{
    [Fact]
    public void AttemptsWaitLongerUpToFourSeconds()
    {
        Assert.Equal([250, 500, 1000, 2000, 4000, 4000], Enumerable.Range(1, 6).Select(a => (int)DeviceRecovery.Delay(a).TotalMilliseconds));
    }

    [Fact]
    public void EachStepHasItsCodeAndSeverity()
    {
        var recovering = DeviceRecovery.Recovering(WebGpuDiagnosticSource.Browser, 2, 1, 3);
        Assert.Equal((WebGpuDiagnosticCode.DeviceRecovering, WebGpuDiagnosticSeverity.Info), (recovering.Code, recovering.Severity));
        Assert.Equal("Recreating the WebGPU device (loss 2, attempt 1 of 3).", recovering.Message);
        var restored = DeviceRecovery.Restored(WebGpuDiagnosticSource.Native, 2, 1);
        Assert.Equal((WebGpuDiagnosticCode.DeviceRestored, WebGpuDiagnosticSeverity.Info, WebGpuDiagnosticSource.Native),
            (restored.Code, restored.Severity, restored.Source));
        var failed = DeviceRecovery.Failed(WebGpuDiagnosticSource.Browser, 1, 3, "No WebGPU adapter.");
        Assert.Equal((WebGpuDiagnosticCode.DeviceRecoveryFailed, WebGpuDiagnosticSeverity.Error), (failed.Code, failed.Severity));
        Assert.EndsWith("(3 attempts): No WebGPU adapter.", failed.Message);
        // A second loss is a new report, not a repeat of the first one.
        Assert.NotEqual(DeviceRecovery.Recovering(WebGpuDiagnosticSource.Browser, 1, 1, 3).Message, recovering.Message);
    }
}
