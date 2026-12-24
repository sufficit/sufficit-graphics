namespace Sufficit.Graphics.WebGpu.Native;

/// <summary>Options for <see cref="NativeRenderer"/>; the defaults match <see cref="WebGpuViewOptions"/>.</summary>
public sealed class NativeRendererOptions
{
    /// <summary>MSAA sample count (1 or 4).</summary>
    public int SampleCount { get; set; } = 4;
    /// <summary>Full-resolution volumetric fog integration steps per ray. Choose 8, 16 or 32 (default). Fixed at renderer creation.</summary>
    public int FogSteps { get; set => field = WgslShaders.ValidateFogSteps(value); } = 32;
    /// <summary>
    /// Resolution divisor of the volumetric fog: 1 (default) integrates it at every pixel in the output pass; 2 at one pixel
    /// in four, in a pass of its own, and rebuilds the others following the depth. Fixed at renderer creation.
    /// </summary>
    public int FogScale { get; set => field = WgslShaders.ValidateFogScale(value); } = 1;
    /// <summary>Add a ground plane under the content.</summary>
    public bool Ground { get; set; } = true;
    /// <summary>Shadow map resolution in texels (fixed for the renderer's lifetime).</summary>
    public int ShadowMapSize { get; set; } = 2048;
    /// <summary>Prefer the discrete GPU when there are several.</summary>
    public bool HighPerformance { get; set; } = true;
    /// <summary>Ask for the CPU fallback adapter (SwiftShader) when the Dawn build provides one.</summary>
    public bool ForceFallbackAdapter { get; set; }
    /// <summary>
    /// Transcoder for KTX2 / Basis Universal textures, owned by the caller: renderers use it but never dispose it, so one
    /// instance can serve several renderers. When null, <see cref="Ktx2TranscoderFactory"/> is used. Without either, KTX2
    /// textures are drawn white with a message.
    /// </summary>
    public IKtx2Transcoder? Ktx2Transcoder { get; set; }
    /// <summary>
    /// Creates a transcoder for each renderer built with these options; that renderer owns it and disposes it (if it is
    /// <see cref="IDisposable"/>) in <see cref="NativeRenderer.Dispose"/>. <c>UseKtx2()</c> from the package
    /// <c>Sufficit.Graphics.WebGpu.Native.Ktx2</c> sets it. Ignored when <see cref="Ktx2Transcoder"/> is set.
    /// </summary>
    public Func<IKtx2Transcoder>? Ktx2TranscoderFactory { get; set; }
    /// <summary>
    /// Measure the GPU time of every render pass with timestamp queries (<see cref="NativeRenderer.GpuMs"/> and
    /// <see cref="NativeRenderer.Passes"/>). The device asks for the feature only when this is on and the adapter has it.
    /// </summary>
    public bool GpuTiming { get; set; }
    /// <summary>
    /// Shade colour and BRDF terms of the scene shader in half precision (WGSL <c>f16</c>) when the adapter has
    /// <c>shader-f16</c>, as <see cref="WebGpuViewOptions.HalfPrecision"/>; <see cref="NativeRenderer.HalfPrecision"/> says
    /// whether it is in use. Off by default.
    /// </summary>
    public bool HalfPrecision { get; set; }
    /// <summary>
    /// Cull large instance sets on the GPU when the device has <c>indirect-first-instance</c>, as
    /// <see cref="WebGpuViewOptions.GpuCulling"/> (default true); <see cref="NativeRenderer.GpuCulling"/> says whether it is in use.
    /// </summary>
    public bool GpuCulling { get; set; } = true;
    /// <summary>Instance count from which an automatic node is culled on the GPU, as <see cref="WebGpuViewOptions.GpuCullingThreshold"/> (default 4096).</summary>
    public int GpuCullingThreshold { get; set; } = 4096;
    /// <summary>
    /// Percentage-closer filter taps of spot and point-light shadow lookups, as <see cref="WebGpuViewOptions.LocalShadowTaps"/>:
    /// 16 (the default) or 4.
    /// </summary>
    public int LocalShadowTaps { get; set; } = 16;
    /// <summary>
    /// How much of a layered terrain material is shaded, as <see cref="WebGpuViewOptions.TerrainQuality"/>
    /// (default <see cref="Sufficit.Graphics.WebGpu.TerrainQuality.High"/>).
    /// </summary>
    public TerrainQuality TerrainQuality { get; set; }
    /// <summary>
    /// How finely the procedural sky is evaluated into its environment, as <see cref="WebGpuViewOptions.SkyQuality"/>
    /// (default <see cref="Sufficit.Graphics.WebGpu.SkyQuality.High"/>).
    /// </summary>
    public SkyQuality SkyQuality { get; set; }
    /// <summary>
    /// Frames between redraws of the far shadow cascades, as <see cref="WebGpuViewOptions.ShadowCascadeInterval"/> (default 1:
    /// every frame, so <see cref="NativeRenderer.Render"/> returns the exact image).
    /// </summary>
    public int ShadowCascadeInterval { get; set; } = 1;
    /// <summary>
    /// The angle in degrees the cascade shadow light may turn before the shadow maps follow, as
    /// <see cref="WebGpuViewOptions.ShadowLightStep"/>. Default 0 here: an offscreen render must not depend on the frames before it.
    /// </summary>
    public float ShadowLightStep { get; set; }
    /// <summary>The distance in metres past which animated casters cast no shadow, as <see cref="WebGpuViewOptions.DynamicShadowDistance"/> (default 0: no limit).</summary>
    public float DynamicShadowDistance { get; set; }
    /// <summary>
    /// Optional GPU memory budget in bytes, as <see cref="WebGpuViewOptions.MemoryBudget"/>: the renderer reports
    /// <see cref="WebGpuDiagnosticCode.MemoryBudgetExceeded"/> once when <see cref="NativeRenderer.Memory"/> goes above it
    /// after a load, an upload or a size change. Null or 0 disables the check.
    /// </summary>
    public long? MemoryBudget { get; set; }
    /// <summary>
    /// Label GPU objects (textures, materials, meshes, pipelines, by id and name) and passes (by kind, inside debug groups)
    /// so that validation messages and captures (RenderDoc, PIX, Xcode) name them. Labels cost strings at
    /// load time and a debug group per pass kind per frame; off by default.
    /// </summary>
    public bool Labels { get; set; }
    /// <summary>
    /// Path of RenderDoc's library (<c>librenderdoc.so</c>, <c>renderdoc.dll</c>) to load before the WebGPU instance, for
    /// <see cref="NativeRenderer.CaptureNextFrame"/>. Null uses RenderDoc only when it is already in the process (the
    /// application was launched from RenderDoc). On Linux the Vulkan capture layer must also be registered (an installed
    /// RenderDoc does it; from the release archive set <c>VK_ADD_LAYER_PATH</c> to its <c>etc/vulkan/implicit_layer.d</c>).
    /// </summary>
    public string? RenderDocLibrary { get; set; }
    /// <summary>
    /// Window renderers only (<see cref="NativeRenderer.CreateForWindow"/>): wait for the display's vertical blank. When false, the
    /// renderer presents through mailbox or immediate mode where the surface offers one.
    /// </summary>
    public bool VSync { get; set; } = true;
}
