using System.Globalization;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// The decisions and wording of device-lost recovery, shared by the browser and the native renderer: how many attempts,
/// how long to wait before each, and the diagnostics of each step.
/// </summary>
internal static class DeviceRecovery
{
    /// <summary>Wait before attempt <paramref name="attempt"/> (1-based): 0.25 s, doubled each time, at most 4 s.</summary>
    internal static TimeSpan Delay(int attempt) => TimeSpan.FromMilliseconds(Math.Min(4000, 250 << Math.Clamp(attempt - 1, 0, 4)));

    internal static WebGpuDiagnostic Recovering(WebGpuDiagnosticSource source, int loss, int attempt, int attempts) =>
        new(WebGpuDiagnosticCode.DeviceRecovering, WebGpuDiagnosticSeverity.Info, source,
            string.Create(CultureInfo.InvariantCulture, $"Recreating the WebGPU device (loss {loss}, attempt {attempt} of {attempts})."));

    internal static WebGpuDiagnostic Restored(WebGpuDiagnosticSource source, int loss, int attempt) =>
        new(WebGpuDiagnosticCode.DeviceRestored, WebGpuDiagnosticSeverity.Info, source,
            string.Create(CultureInfo.InvariantCulture, $"WebGPU device restored after loss {loss} (attempt {attempt}); every resource is uploaded again."));

    internal static WebGpuDiagnostic Failed(WebGpuDiagnosticSource source, int loss, int attempts, string? reason) =>
        new(WebGpuDiagnosticCode.DeviceRecoveryFailed, WebGpuDiagnosticSeverity.Error, source,
            string.Create(CultureInfo.InvariantCulture, $"The WebGPU device could not be recreated after loss {loss} ({attempts} attempts): {reason}"), reason);
}
