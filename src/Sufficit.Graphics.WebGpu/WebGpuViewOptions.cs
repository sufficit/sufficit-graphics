namespace Sufficit.Graphics.WebGpu;

/// <summary>Options for <see cref="WebGpuRenderer"/>.</summary>
public sealed class WebGpuViewOptions
{
    /// <summary>Clear colour as linear RGBA (already display-encoded values are fine for dark backgrounds).</summary>
    public float[] ClearColor { get; set; } = [.06f, .07f, .09f, 1];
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
    /// <summary>
    /// Measure the GPU time of every render pass with timestamp queries (<see cref="WebGpuStats.GpuMs"/> and
    /// <see cref="WebGpuStats.Passes"/>). The device asks for <c>timestamp-query</c> only when this is on and the adapter
    /// has it; without the feature the figures stay null. Results arrive a few frames late and never stall a frame. Chrome
    /// rounds timestamps to 100 µs unless it runs with <c>--enable-webgpu-developer-features</c>.
    /// </summary>
    public bool GpuTiming { get; set; }
    /// <summary>
    /// Optional GPU memory budget in bytes. When the estimate (<see cref="WebGpuRenderer.Memory"/>) goes above it after
    /// an upload or a resize, the renderer reports <see cref="WebGpuDiagnosticCode.MemoryBudgetExceeded"/> once (again
    /// only after it has dropped below). Null (the default) or 0 disables the check. Nothing is evicted.
    /// </summary>
    public long? MemoryBudget { get; set; }
    /// <summary>
    /// Attempts to recreate a lost device (driver reset, GPU process crash) before giving up, waiting 0.25, 0.5, 1 s and
    /// so on between them. 0 disables recovery: a lost device then leaves the canvas as it was.
    /// </summary>
    public int DeviceRecoveryAttempts { get; set; } = 3;
    /// <summary>
    /// Label GPU objects (textures, materials, meshes, pipelines, by id and name) and passes (by kind, inside debug groups)
    /// so that validation messages and captures (RenderDoc, PIX, Xcode, WebGPU Inspector) name them. Labels cost strings at
    /// load time and a debug group per pass kind per frame; off by default.
    /// </summary>
    public bool Labels { get; set; }
    /// <summary>
    /// The largest device pixel ratio the canvas renders at; 0 or less uses the screen's own. Phones report 2.5 to 3.5, so
    /// their canvases have up to three times the pixels of a ratio of 2 for little visible gain, and every pass pays per
    /// pixel (a Galaxy A51 at 2.625 shades 1.84 million pixels for a full-screen view). The default, 2, leaves desktops
    /// and most laptops untouched; the browser scales the canvas up to its CSS size.
    /// </summary>
    public float MaxPixelRatio { get; set; } = 2;
    /// <summary>
    /// Draw while encoded images (PNG, JPEG, KTX2) are still decoding: a neutral stand-in is bound and each texture takes
    /// its place when ready. Off by default: the first frame of a scene then waits for all of its textures. Masked and
    /// blended materials stay invisible until their base colour arrives.
    /// </summary>
    public bool ProgressiveTextures { get; set; }
    /// <summary>Let the user orbit and zoom with pointer and wheel.</summary>
    public bool Interactive { get; set; } = true;
    /// <summary>
    /// The device class whose quality defaults apply. <see cref="DeviceClass.Automatic"/> (the default) recognises mobile
    /// GPUs from the adapter; <see cref="RenderQuality"/> (<see cref="WebGpuRenderer.Quality"/>) reports the choices made.
    /// </summary>
    public DeviceClass DeviceClass { get; set; }
    /// <summary>
    /// On a mobile GPU these values replace <see cref="SampleCount"/>, <see cref="ShadowMapSize"/>, <see cref="MaxPixelRatio"/>,
    /// <see cref="HalfPrecision"/>, <see cref="LocalShadowTaps"/>, <see cref="TerrainQuality"/> and <see cref="DynamicResolution"/>, and set the shadow cascades,
    /// bloom levels, local shadow budgets and map sizes, the lights per pixel and what <see cref="AmbientOcclusionQuality.Automatic"/> means. Null uses this object's values on every device.
    /// </summary>
    public MobileQuality? Mobile { get; set; } = new();
    /// <summary>
    /// Shade colour and BRDF terms of the scene shader in half precision (WGSL <c>f16</c>) when the adapter has
    /// <c>shader-f16</c>; positions, depth, shadow lookups and light radiance stay in single precision. Off by default
    /// (on a Mali-G72 it was slower, see <see cref="MobileQuality.HalfPrecision"/>, which applies on mobile GPUs instead).
    /// </summary>
    public bool HalfPrecision { get; set; }
    /// <summary>
    /// Percentage-closer filter taps of spot and point-light shadow lookups: 16 (a Poisson disc, the default) or 4 (a rotated
    /// grid; values from 1 to 4). The scene module is built with that filter at creation. On mobile GPUs
    /// <see cref="MobileQuality.LocalShadowTaps"/> applies instead.
    /// </summary>
    public int LocalShadowTaps { get; set; } = 16;
    /// <summary>
    /// How much of a layered terrain material (<see cref="Sufficit.Graphics.Assets.Material.Terrain"/>) is shaded: the default,
    /// <see cref="Sufficit.Graphics.WebGpu.TerrainQuality.High"/>, keeps the layers' normal maps and height blending. On mobile GPUs
    /// <see cref="MobileQuality.TerrainQuality"/> applies instead. Fixed for the renderer's lifetime.
    /// </summary>
    public TerrainQuality TerrainQuality { get; set; }
    /// <summary>
    /// How finely the procedural sky (<see cref="SceneLighting.Sky"/>) is evaluated into its environment: the default,
    /// <see cref="Sufficit.Graphics.WebGpu.SkyQuality.High"/>, keeps the sizes of C27. On mobile GPUs
    /// <see cref="MobileQuality.SkyQuality"/> applies instead. Fixed for the renderer's lifetime.
    /// </summary>
    public SkyQuality SkyQuality { get; set; }
    /// <summary>
    /// Frames between redraws of the far shadow cascades while what they show keeps changing (animated casters, wind, a
    /// moving camera or sun): with n, cascade 1 is redrawn every n frames, cascade 2 every 2n, cascade 3 every 4n (at most
    /// every 8), each on its own frames, and keeps the projection it was drawn with meanwhile (a cascade that no longer
    /// covers its slice of the view is redrawn at once). The first cascade is redrawn whenever anything in it changes, so
    /// shadows near the camera never lag. Default 1 (every cascade every frame, the exact image); on mobile GPUs
    /// <see cref="MobileQuality.ShadowCascadeInterval"/> applies instead. A cascade redrawn less often is fitted 12.5%
    /// larger. Has no effect while <see cref="SceneLighting.ShadowMapCaching"/> is off.
    /// </summary>
    public int ShadowCascadeInterval { get; set; } = 1;
    /// <summary>
    /// The angle in degrees the cascade shadow light (the sun, the sky's sun or moon, the first directional light) may turn
    /// before the shadow maps are fitted to its new direction; shading always uses the current direction. A slowly moving
    /// sun then redraws the cascades a few times a second instead of every frame. Default 0.05 (a 10 m mast's shadow moves
    /// under 2 cm per step at 45 degrees of elevation); 0 follows the light every frame. On mobile GPUs
    /// <see cref="MobileQuality.ShadowLightStep"/> applies instead.
    /// </summary>
    public float ShadowLightStep { get; set; } = .05f;
    /// <summary>
    /// Animated casters (skinned, morphed or swaying in the wind) farther than this from the camera, in metres, cast no
    /// shadow; 0 (the default) lets them cast up to <see cref="SceneLighting.ShadowDistance"/>. Static casters are not
    /// affected (their shadow maps are cached). On mobile GPUs <see cref="MobileQuality.DynamicShadowDistance"/> applies instead.
    /// </summary>
    public float DynamicShadowDistance { get; set; }
    /// <summary>Dynamic resolution on desktop-class GPUs (null, the default: always the canvas resolution). See <see cref="Sufficit.Graphics.WebGpu.DynamicResolution"/>.</summary>
    public DynamicResolution? DynamicResolution { get; set; }

    /// <summary>
    /// Cull large instance sets (<see cref="NodeInstances"/> with at least <see cref="GpuCullingThreshold"/> instances, or
    /// <see cref="InstanceCulling.Gpu"/>) in a compute pass with indirect draws, when the adapter has
    /// <c>indirect-first-instance</c> (default true). Otherwise, and for small sets, every instance is culled and batched in C#.
    /// </summary>
    public bool GpuCulling { get; set; } = true;
    /// <summary>Instance count from which an <see cref="InstanceCulling.Automatic"/> node is culled on the GPU (default 4096).</summary>
    public int GpuCullingThreshold { get; set; } = 4096;

    internal WebGpuViewOptions Clone() => (WebGpuViewOptions)MemberwiseClone();
}
