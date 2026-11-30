namespace Sufficit.Graphics.WebGpu.Native;

/// <summary>Options for <see cref="NativeRenderer"/>; the defaults match <see cref="WebGpuViewOptions"/>.</summary>
public sealed class NativeRendererOptions
{
    /// <summary>MSAA sample count (1 or 4).</summary>
    public int SampleCount { get; set; } = 4;
    /// <summary>Add a ground plane under the content.</summary>
    public bool Ground { get; set; } = true;
    /// <summary>Shadow map resolution in texels (fixed for the renderer's lifetime).</summary>
    public int ShadowMapSize { get; set; } = 2048;
    /// <summary>Prefer the discrete GPU when there are several.</summary>
    public bool HighPerformance { get; set; } = true;
    /// <summary>Ask for the CPU fallback adapter (SwiftShader) when the Dawn build provides one.</summary>
    public bool ForceFallbackAdapter { get; set; }
    /// <summary>
    /// Transcoder for KTX2 / Basis Universal textures. <c>UseKtx2()</c> from the package
    /// <c>Sufficit.Graphics.WebGpu.Native.Ktx2</c> sets it; without one they are drawn white with a message.
    /// </summary>
    public IKtx2Transcoder? Ktx2Transcoder { get; set; }
    /// <summary>
    /// Window renderers only (<see cref="NativeRenderer.CreateForWindow"/>): wait for the display's vertical blank. When false, the
    /// renderer presents through mailbox or immediate mode where the surface offers one.
    /// </summary>
    public bool VSync { get; set; } = true;
}
