namespace Sufficit.Graphics.WebGpu;

/// <summary>Why WebGPU cannot be used on a page.</summary>
public enum WebGpuUnavailableReason
{
    /// <summary>WebGPU can be used.</summary>
    None,
    /// <summary>The page is not a secure context (HTTPS or localhost), so the browser hides WebGPU.</summary>
    InsecureContext,
    /// <summary>The browser does not implement WebGPU.</summary>
    NotSupported,
    /// <summary>The browser implements WebGPU but found no usable graphics adapter (driver, blocklist or a disabled flag).</summary>
    NoAdapter,
    /// <summary>An adapter exists but the renderer could not start on it.</summary>
    Failed
}
