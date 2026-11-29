using Microsoft.JSInterop;

namespace Sufficit.Graphics.WebGpu;

public sealed partial class WebGpuRenderer
{
    /// <summary>
    /// Asks the browser whether WebGPU can be used here: API present, secure context and an adapter. Use it to decide
    /// what to show before creating a renderer; <see cref="WebGpuView"/> does this on its own.
    /// </summary>
    public static async Task<WebGpuAvailability> ProbeAsync(IJSRuntime js)
    {
        var module = await js.InvokeAsync<IJSObjectReference>("import", ModulePath);
        try
        {
            var probe = await module.InvokeAsync<ProbeResult>("probe");
            return WebGpuAvailability.From(probe.Api, probe.Secure, probe.Adapter, probe.Platform, probe.UserAgent, probe.Error);
        }
        finally { await module.DisposeAsync(); }
    }
}
