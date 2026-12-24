namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// The quality a renderer uses on a mobile, tile-based GPU (<see cref="DeviceClass.Mobile"/>), in place of the matching
/// options of <see cref="WebGpuViewOptions"/>. The defaults come from measurements on a Galaxy A51 (Mali-G72 MP3, C23 in
/// <c>docs/activities/202612010100-mobile-performance.md</c>); change a property to override one choice, or set
/// <see cref="WebGpuViewOptions.Mobile"/> to null to use the desktop options everywhere. <see cref="WebGpuRenderer.Quality"/> reports what was chosen.
/// </summary>
public sealed class MobileQuality
{
    /// <summary>MSAA sample count (1 or 4). Default 4: on a tile-based GPU the samples stay in tile memory.</summary>
    public int SampleCount { get; set; } = 4;
    /// <summary>Directional shadow map resolution in texels. Default 1024 (desktop 2048): a quarter of the depth writes per cascade.</summary>
    public int ShadowMapSize { get; set; } = 1024;
    /// <summary>The most directional shadow cascades drawn, whatever <see cref="SceneLighting.ShadowCascades"/> asks. Default 2.</summary>
    public int MaxShadowCascades { get; set; } = 2;
    /// <summary>Bloom mip levels (1 to 6; desktop 6). Default 4: the two smallest levels add passes for little visible glow.</summary>
    public int BloomMips { get; set; } = 4;
    /// <summary>The largest device pixel ratio (see <see cref="WebGpuViewOptions.MaxPixelRatio"/>). Default 2.</summary>
    public float MaxPixelRatio { get; set; } = 2;
    /// <summary>
    /// What <see cref="AmbientOcclusionQuality.Automatic"/> stands for. Default <see cref="AmbientOcclusionQuality.Medium"/>
    /// (half resolution); the desktop uses <see cref="AmbientOcclusionQuality.High"/>.
    /// </summary>
    public AmbientOcclusionQuality AmbientOcclusion { get; set; } = AmbientOcclusionQuality.Medium;
    /// <summary>
    /// Shade colour and BRDF terms in half precision when the adapter has <c>shader-f16</c> (see
    /// <see cref="WebGpuViewOptions.HalfPrecision"/>). Default false: on a Mali-G72 the opaque and shadow passes took about
    /// 8% longer with it (the conversions cost more than the packed arithmetic saves; the pass is bound by texture
    /// sampling and shadow lookups). Measure on the target device before turning it on.
    /// </summary>
    public bool HalfPrecision { get; set; }
    /// <summary>
    /// The most spot lights with shadows (0 to 8), whatever <see cref="SceneLighting.SpotShadows"/> asks. Default 2: each
    /// shadowed light adds a map pass and a filtered lookup per lit pixel (C25).
    /// </summary>
    public int SpotShadows { get; set; } = 2;
    /// <summary>
    /// The most point lights with cube shadows (0 to 4), whatever <see cref="SceneLighting.PointShadows"/> asks. Default 1:
    /// a cube shadow is six map passes.
    /// </summary>
    public int PointShadows { get; set; } = 1;
    /// <summary>The largest spot-light shadow map in texels (desktop: <see cref="SceneLighting.SpotShadowMapSize"/>, 1024 by default). Default 512.</summary>
    public int SpotShadowMapSize { get; set; } = 512;
    /// <summary>The largest point-light shadow face in texels (desktop: <see cref="SceneLighting.PointShadowMapSize"/>, 512 by default). Default 256.</summary>
    public int PointShadowMapSize { get; set; } = 256;
    /// <summary>
    /// Percentage-closer filter taps of spot and point-light shadow lookups (see <see cref="WebGpuViewOptions.LocalShadowTaps"/>).
    /// Default 4: on a Mali-G72 the 16-tap filter took about a third of the lights demo's opaque pass.
    /// </summary>
    public int LocalShadowTaps { get; set; } = 4;

    /// <summary>Volumetric fog integration steps on mobile GPUs (8, 16 or 32). Null inherits <see cref="WebGpuViewOptions.FogSteps"/>.</summary>
    public int? FogSteps { get; set => field = value is { } steps ? WgslShaders.ValidateFogSteps(steps) : null; }
    /// <summary>Fog resolution divisor on mobile GPUs (1 or 2). Null inherits <see cref="WebGpuViewOptions.FogScale"/>.</summary>
    public int? FogScale { get; set => field = value is { } scale ? WgslShaders.ValidateFogScale(scale) : null; }
    /// <summary>
    /// The most point and spot lights shaded per pixel, the most significant kept (see <see cref="SceneLighting.MaxLightsPerPixel"/>;
    /// 0: no limit). Default 8: it bounds the cost where many lights overlap without visible seams in the lights demo (0.01% of
    /// the pixels changed on a Galaxy A51). 4 saved another 3.5 ms of the demo's 16 ms opaque pass at 411x650 but left visible
    /// cluster edges on surfaces lit by more than four comparable lights (C25 in
    /// <c>docs/activities/202612010100-mobile-performance.md</c>).
    /// </summary>
    public int MaxLightsPerPixel { get; set; } = 8;
    /// <summary>
    /// How much of a layered terrain material is shaded (see <see cref="WebGpuViewOptions.TerrainQuality"/>). Default
    /// <see cref="Sufficit.Graphics.WebGpu.TerrainQuality.Medium"/>: on a Mali-G72 the four layer normal maps cost a full-screen terrain about
    /// 3.5 ms of a 27 ms frame at 411x650, and without them the layered ground runs at the cost of one texture composed on
    /// the CPU (C31 in <c>docs/activities/202612011039-sky-crowds-vegetation-terrain.md</c>).
    /// </summary>
    public TerrainQuality TerrainQuality { get; set; } = TerrainQuality.Medium;
    /// <summary>
    /// How finely the procedural sky is evaluated into its environment (see <see cref="WebGpuViewOptions.SkyQuality"/>).
    /// Default <see cref="Sufficit.Graphics.WebGpu.SkyQuality.Medium"/>: on a Mali-G72 every new environment of a moving sun
    /// cost 85 to 135 ms of GPU prefilter in one frame and about 2.4 ms of C# in every frame at <c>High</c>
    /// (C33 in <c>docs/activities/202612020218-shadows-sun-readback-shapes.md</c>).
    /// </summary>
    public SkyQuality SkyQuality { get; set; } = SkyQuality.Medium;
    /// <summary>
    /// Frames between redraws of the far shadow cascade while its casters keep changing (see
    /// <see cref="WebGpuViewOptions.ShadowCascadeInterval"/>). Default 2: with the two mobile cascades, the far one is redrawn
    /// every other frame (C32 in <c>docs/activities/202612020218-shadows-sun-readback-shapes.md</c>).
    /// </summary>
    public int ShadowCascadeInterval { get; set; } = 2;
    /// <summary>
    /// The angle in degrees the cascade shadow light may turn before the shadow maps follow (see
    /// <see cref="WebGpuViewOptions.ShadowLightStep"/>). Default 0.1.
    /// </summary>
    public float ShadowLightStep { get; set; } = .1f;
    /// <summary>
    /// Animated casters (skinned, morphed or swaying in the wind) farther than this from the camera, in metres, cast no
    /// shadow (see <see cref="WebGpuViewOptions.DynamicShadowDistance"/>; 0: no limit). Default 30.
    /// </summary>
    public float DynamicShadowDistance { get; set; } = 30;
    /// <summary>Dynamic resolution on mobile GPUs (null: always the canvas resolution). Default: hold 30 frames per second, down to half the resolution per axis.</summary>
    public DynamicResolution? DynamicResolution { get; set; } = new();
}
