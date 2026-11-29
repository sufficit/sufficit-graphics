namespace Sufficit.Graphics.WebGpu;

public sealed partial class WebGpuRenderer
{
    // Raw facts from the executor's probe(); WebGpuAvailability turns them into a reason and a message.
    private sealed record ProbeResult(bool Api, bool Secure, bool Adapter, string? Platform, string? UserAgent, string? Error);
}
