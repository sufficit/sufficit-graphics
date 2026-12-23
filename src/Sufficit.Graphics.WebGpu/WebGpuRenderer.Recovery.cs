using Microsoft.JSInterop;

namespace Sufficit.Graphics.WebGpu;

public sealed partial class WebGpuRenderer
{
    private bool _recovering, _disposed;
    private int _losses;
    // The device is gone or being replaced: no frame is built and nothing is uploaded until the new one is ready.
    private bool _replacingDevice, _lostAgain;
    // Counts device replacements, so that an upload that was waiting when one began knows it is stale.
    private int _deviceEpoch;

    private void BeginDeviceReplacement()
    {
        _replacingDevice = true;
        _deviceEpoch++;
    }

    // Everything is uploaded again by the next frame: resources from the first id, the environment, every slot.
    private void EndDeviceReplacement()
    {
        (_uploaded, _uploadedEnvironment, _appliedEnvironment) = (default, null, null);
        _replacingDevice = false;
    }

    /// <summary>
    /// Raised when a lost device could not be recreated after <see cref="WebGpuViewOptions.DeviceRecoveryAttempts"/>
    /// attempts. <c>WebGpuView</c> shows its unavailable panel with this availability.
    /// </summary>
    public event Action<WebGpuAvailability>? RecoveryFailed;

    // The executor reported a lost device: C# holds everything needed to rebuild (GpuResources, the environment, the
    // self-describing packet), so it asks for a new device and uploads again. A loss reported during a recovery fails that attempt.
    internal void DeviceLost()
    {
        if (_disposed || _options.DeviceRecoveryAttempts <= 0) return;
        if (_recovering)
        {
            _lostAgain = true;
            return;
        }
        BeginDeviceReplacement();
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
                    _lostAgain = false;
                    await _executor.RecoverAsync();
                    _maxTextureDimension = await _executor.MaxTextureDimensionAsync();
                    if (_lostAgain)
                    {
                        reason = "the new device was lost too";
                        continue;
                    }
                    EndDeviceReplacement();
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
