namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// What a <see cref="WebGpuDiagnostic"/> reports. The numeric values are stable: they may be logged, stored or compared
/// across versions, and new codes are only appended.
/// </summary>
public enum WebGpuDiagnosticCode
{
    /// <summary>A fact the renderer does not classify (a newer executor reporting a kind this version does not know).</summary>
    Other = 0,
    /// <summary>
    /// A WGSL compiler message (<c>getCompilationInfo</c>): <see cref="WebGpuDiagnostic.Detail"/> names the shader module.
    /// Any error or warning is a bug of the renderer.
    /// </summary>
    ShaderCompilation = 1,
    /// <summary>A WebGPU validation error (browser: uncaptured error event; native: Dawn error scopes).</summary>
    Validation = 2,
    /// <summary>The GPU ran out of memory while creating a resource.</summary>
    OutOfMemory = 3,
    /// <summary>An internal error of the WebGPU implementation (for example a shader the driver could not compile).</summary>
    Internal = 4,
    /// <summary>
    /// The device was lost (driver reset, GPU process crash); <see cref="WebGpuDiagnostic.Detail"/> holds the reason. The
    /// renderer then recreates the device (<see cref="DeviceRecovering"/>, <see cref="DeviceRestored"/>).
    /// </summary>
    DeviceLost = 5,
    /// <summary>
    /// A texture could not be decoded or created; it is drawn white. <see cref="WebGpuDiagnostic.ResourceId"/> is the
    /// texture id and <see cref="WebGpuDiagnostic.Detail"/> its MIME type.
    /// </summary>
    TextureDecodeFailed = 6,
    /// <summary>A KTX2 texture met a native renderer without a transcoder (reference <c>Sufficit.Graphics.WebGpu.Native.Ktx2</c> and call <c>UseKtx2()</c>).</summary>
    Ktx2Unavailable = 7,
    /// <summary>Building or replaying a frame threw; the frame is skipped and the next one is tried.</summary>
    FrameFailed = 8,
    /// <summary>The environment map (<see cref="SceneLighting.Environment"/>) could not be prepared or uploaded; the previous lighting stays.</summary>
    EnvironmentFailed = 9,
    /// <summary>The synchronous frame exports could not be loaded in a WebAssembly page: every frame takes the asynchronous path (Blazor Server always does, without this report).</summary>
    SyncFramesUnavailable = 10,
    /// <summary>
    /// The estimated GPU memory (<see cref="GpuMemory"/>) went above the budget set in <c>MemoryBudget</c> of the view or
    /// renderer options. Raised again only after the estimate has dropped below the budget.
    /// </summary>
    MemoryBudgetExceeded = 11,
    /// <summary>
    /// After a <see cref="DeviceLost"/>, the renderer is creating a new device (one report per attempt, with the loss and
    /// attempt numbers in the message).
    /// </summary>
    DeviceRecovering = 12,
    /// <summary>A new device replaced a lost one; every resource is uploaded again and the next frame sends every object.</summary>
    DeviceRestored = 13,
    /// <summary>Every recovery attempt failed: the view stops drawing and shows why (<c>WebGpuView</c> switches to its unavailable panel).</summary>
    DeviceRecoveryFailed = 14,
    /// <summary>
    /// The loaded asset uses an extension the reader ignores (<see cref="Sufficit.Graphics.Assets.AssetNoteKind.IgnoredExtension"/>):
    /// it may look different from other viewers. <see cref="WebGpuDiagnostic.Detail"/> is the extension name.
    /// </summary>
    UnsupportedExtension = 15,
    /// <summary>
    /// Another load-time fact about the asset (<see cref="Scene.LoadNotes"/>): a required extension, derived normals or
    /// tangents, KTX2 textures, decoded Draco or meshopt geometry. <see cref="WebGpuDiagnostic.Detail"/> is the note kind or extension.
    /// </summary>
    AssetInfo = 16,
    /// <summary>
    /// A texture is larger than the device's <c>maxTextureDimension2D</c>. Encoded images are uploaded halved until they fit
    /// (the message gives both sizes); KTX2 files cannot be scaled and are drawn white. <see cref="WebGpuDiagnostic.ResourceId"/>
    /// is the texture id.
    /// </summary>
    TextureTooLarge = 17,
}
