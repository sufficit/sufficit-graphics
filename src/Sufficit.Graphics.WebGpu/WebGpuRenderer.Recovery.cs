using Microsoft.JSInterop;

namespace Sufficit.Graphics.WebGpu;

public sealed partial class WebGpuRenderer
{
    private bool _recovering, _disposed;
    private int _losses;

    /// <summary>
    /// Raised when a lost device could not be recreated after <see cref="WebGpuViewOptions.DeviceRecoveryAttempts"/>
    /// attempts. <c>WebGpuView</c> shows its unavailable panel with this availability.
    /// </summary>
    public event Action<WebGpuAvailability>? RecoveryFailed;

    // The executor reported a lost device: C# holds everything needed to rebuild (GpuResources, the environment, the
    // self-describing packet), so it asks for a new device and uploads again. Repeated reports during a recovery are ignored.
    internal void DeviceLost()
    {
        if (_recovering || _disposed || _options.DeviceRecoveryAttempts <= 0) return;
        _ = RecoverAsync();
    }

    private async Task RecoverAsync()
    {
        _recovering = true;
        var loss = ++_losses;
        var attempts = _options.DeviceRecoveryAttempts;
        string? reason = null;
        try
        {
            for (var attempt = 1; attempt <= attempts; attempt++)
            {
                await Task.Delay(DeviceRecovery.Delay(attempt));
                if (_disposed) return;
                Report(DeviceRecovery.Recovering(WebGpuDiagnosticSource.Browser, loss, attempt, attempts));
                try
                {
                    await _executor.RecoverAsync();
                    _maxTextureDimension = await _executor.MaxTextureDimensionAsync();
                    _mobileGpu = await IsMobileAsync(_executor);
                    if (_frame is { } frame) frame.MobileGpu = _mobileGpu;
                    // Everything is uploaded again by the next frame: resources from the first id, the environment, every slot.
                    (_uploaded, _uploadedEnvironment, _appliedEnvironment) = (default, null, null);
                    Report(DeviceRecovery.Restored(WebGpuDiagnosticSource.Browser, loss, attempt));
                    return;
                }
                catch (JSException e) { reason = e.Message; }
            }
            Report(DeviceRecovery.Failed(WebGpuDiagnosticSource.Browser, loss, attempts, reason));
            RecoveryFailed?.Invoke(WebGpuAvailability.StartFailed(reason ?? "the device was lost"));
        }
        catch (JSDisconnectedException) { }
        finally { _recovering = false; }
    }
}
