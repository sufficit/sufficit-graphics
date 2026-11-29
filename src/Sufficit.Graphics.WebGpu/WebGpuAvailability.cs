namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Result of probing the browser for WebGPU, with a message and a hint ready to show to the user. There is no fallback
/// renderer: when WebGPU is missing, <see cref="WebGpuView"/> shows this instead of a blank canvas.
/// </summary>
/// <param name="Reason">Why WebGPU cannot be used, or <see cref="WebGpuUnavailableReason.None"/>.</param>
/// <param name="Message">One sentence that states the problem.</param>
/// <param name="Hint">What the user can do about it.</param>
/// <param name="Detail">Technical detail (the browser error), when there is one.</param>
public sealed record WebGpuAvailability(WebGpuUnavailableReason Reason, string Message, string Hint, string? Detail = null)
{
    /// <summary>True when the renderer can start.</summary>
    public bool Available => Reason == WebGpuUnavailableReason.None;

    /// <summary>Builds the result from what the browser reported. The wording is decided here, not in JavaScript.</summary>
    /// <param name="hasApi">The browser exposes <c>navigator.gpu</c>.</param>
    /// <param name="secureContext">The page is a secure context.</param>
    /// <param name="hasAdapter">An adapter was returned.</param>
    /// <param name="platform">Operating system as reported by the browser.</param>
    /// <param name="userAgent">User agent string.</param>
    /// <param name="detail">Browser error, if any.</param>
    public static WebGpuAvailability From(bool hasApi, bool secureContext, bool hasAdapter, string? platform, string? userAgent, string? detail = null)
    {
        if (hasApi && hasAdapter) return new(WebGpuUnavailableReason.None, "WebGPU is available.", "", detail);
        if (!hasApi && !secureContext)
            return new(WebGpuUnavailableReason.InsecureContext, "WebGPU is not available on this page.",
                "Browsers only expose WebGPU on secure pages. Open this page over HTTPS (or on localhost).", detail);
        if (!hasApi)
            return new(WebGpuUnavailableReason.NotSupported, "This browser does not support WebGPU.",
                "Use a current version of Chrome, Edge, Safari 26 or later, or Firefox 141 or later.", detail);
        var (system, agent) = (platform ?? "", userAgent ?? "");
        var linux = system.Contains("Linux", StringComparison.OrdinalIgnoreCase) && !agent.Contains("Android", StringComparison.OrdinalIgnoreCase);
        var chromium = agent.Contains("Chrome/", StringComparison.Ordinal);
        var hint = linux && chromium
            ? "Chrome on Linux does not enable WebGPU by default yet. Turn on chrome://flags/#enable-unsafe-webgpu and chrome://flags/#enable-vulkan, then restart the browser."
            : "Check that hardware acceleration is on in the browser settings and that the graphics driver is up to date" +
              (chromium ? " (chrome://gpu shows why the adapter was rejected)." : ".");
        return new(WebGpuUnavailableReason.NoAdapter, "WebGPU found no usable graphics adapter.", hint, detail);
    }

    /// <summary>The renderer failed to start although the probe succeeded.</summary>
    /// <param name="detail">Browser error.</param>
    public static WebGpuAvailability StartFailed(string detail) => new(WebGpuUnavailableReason.Failed, "The WebGPU renderer could not start.",
        "Reload the page. If it keeps failing, update the browser and the graphics driver.", detail);
}
