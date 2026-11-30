using Microsoft.JSInterop;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Viewer;

/// <summary>
/// The viewer's <c>shaders=&lt;url&gt;</c> option, a development aid: every two seconds it fetches <c>&lt;url&gt;/&lt;name&gt;.wgsl</c>
/// for each module (missing files keep the built-in source) and, when any text changed, calls
/// <see cref="WebGpuRenderer.ReloadShadersAsync"/>. Serve a directory written by <c>sufficit-graphics shaders &lt;dir&gt;</c>
/// next to the viewer, edit and save: compiler errors appear in the status line and the overlay.
/// </summary>
internal static class ShaderPoller
{
    internal static async Task RunAsync(HttpClient http, WebGpuRenderer renderer, string url, Func<bool> stopped)
    {
        var baseUrl = url.TrimEnd('/') + "/";
        Dictionary<string, string>? last = null;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        do
        {
            if (stopped()) return;
            var sources = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var name in WgslSources.Names)
            {
                try
                {
                    using var response = await http.GetAsync(baseUrl + name + WgslSources.FileExtension);
                    // A missing file falls back to the viewer's index page (the SPA fallback) or a 404: keep the built-in source.
                    if (response.IsSuccessStatusCode && response.Content.Headers.ContentType?.MediaType != "text/html")
                        sources[name] = await response.Content.ReadAsStringAsync();
                }
                catch (HttpRequestException) { }
            }
            // Nothing served yet, or nothing changed: keep what is compiled.
            if (last is null && sources.Count == 0) { last = sources; continue; }
            if (last is not null && sources.Count == last.Count && sources.All(s => last.GetValueOrDefault(s.Key) == s.Value)) continue;
            last = sources;
            try
            {
                await renderer.ReloadShadersAsync(sources);
                Console.WriteLine($"shaders reloaded from {baseUrl}: {string.Join(", ", sources.Keys)}");
            }
            catch (Exception e) when (e is JSException or JSDisconnectedException or ObjectDisposedException) { return; }
        }
        while (await timer.WaitForNextTickAsync());
    }
}
