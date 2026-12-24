namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// The quality choices a renderer made from its options and adapter (<see cref="WebGpuRenderer.Quality"/>): the device
/// class and, for it, the values in use. Decided once at creation by C# (<c>RenderQualityDecision</c>).
/// </summary>
/// <param name="DeviceClass">The device class in use (never <see cref="DeviceClass.Automatic"/>).</param>
/// <param name="SampleCount">MSAA samples.</param>
/// <param name="ShadowMapSize">Directional shadow map resolution in texels.</param>
/// <param name="MaxShadowCascades">The most directional shadow cascades drawn.</param>
/// <param name="BloomMips">Bloom mip levels.</param>
/// <param name="MaxPixelRatio">The largest device pixel ratio of the canvas (0: the screen's own).</param>
/// <param name="AmbientOcclusion">What <see cref="AmbientOcclusionQuality.Automatic"/> stands for.</param>
/// <param name="HalfPrecision">The scene shader shades colour and BRDF terms in half precision (the device has <c>shader-f16</c>).</param>
/// <param name="DynamicResolution">Dynamic resolution settings, or null when the scene always renders at the canvas resolution.</param>
public sealed record RenderQuality(DeviceClass DeviceClass, int SampleCount, int ShadowMapSize, int MaxShadowCascades, int BloomMips,
    float MaxPixelRatio, AmbientOcclusionQuality AmbientOcclusion, bool HalfPrecision, DynamicResolution? DynamicResolution)
{
    /// <summary>The most spot lights with shadows, whatever <see cref="SceneLighting.SpotShadows"/> asks (desktop 8, the most there are).</summary>
    public int MaxSpotShadows { get; init; } = SpotShadowPlanner.MaxSpotShadows;

    /// <summary>The most point lights with cube shadows, whatever <see cref="SceneLighting.PointShadows"/> asks (desktop 4, the most there are).</summary>
    public int MaxPointShadows { get; init; } = PointShadowPlanner.MaxPointShadows;

    /// <summary>The largest spot-light shadow map in texels, whatever <see cref="SceneLighting.SpotShadowMapSize"/> asks (0: no cap, the desktop).</summary>
    public int MaxSpotShadowMapSize { get; init; }

    /// <summary>The largest point-light shadow face in texels, whatever <see cref="SceneLighting.PointShadowMapSize"/> asks (0: no cap, the desktop).</summary>
    public int MaxPointShadowMapSize { get; init; }

    /// <summary>Percentage-closer filter taps of spot and point-light shadow lookups: 16 (desktop) or 4.</summary>
    public int LocalShadowTaps { get; init; } = 16;

    /// <summary>Full-resolution volumetric fog integration steps per ray in the output module.</summary>
    public int FogSteps { get; init; } = 32;

    /// <summary>Resolution divisor of the volumetric fog (1: every pixel, in the output pass; 2: a half-resolution pass).</summary>
    public int FogScale { get; init; } = 1;

    /// <summary>
    /// The most point and spot lights shaded per pixel (per light cluster), the most significant kept, whatever
    /// <see cref="SceneLighting.MaxLightsPerPixel"/> asks (0: no limit, the desktop).
    /// </summary>
    public int MaxLightsPerPixel { get; init; }

    /// <summary>
    /// Large instance sets are culled on the GPU (<see cref="WebGpuViewOptions.GpuCulling"/> and the adapter's
    /// <c>indirect-first-instance</c>); false keeps every instance on the CPU path.
    /// </summary>
    public bool GpuCulling { get; init; }

    /// <summary>
    /// How much of a layered terrain material is shaded (<see cref="WebGpuViewOptions.TerrainQuality"/>; on mobile GPUs
    /// <see cref="MobileQuality.TerrainQuality"/>, <see cref="Sufficit.Graphics.WebGpu.TerrainQuality.Medium"/> by default).
    /// </summary>
    public TerrainQuality TerrainQuality { get; init; }

    /// <summary>
    /// How finely the procedural sky is evaluated into its environment (<see cref="WebGpuViewOptions.SkyQuality"/>; on mobile
    /// GPUs <see cref="MobileQuality.SkyQuality"/>, <see cref="Sufficit.Graphics.WebGpu.SkyQuality.Medium"/> by default).
    /// </summary>
    public SkyQuality SkyQuality { get; init; }

    /// <summary>
    /// Frames between redraws of the second shadow cascade while its casters keep changing (animation, wind, a moving
    /// camera or sun): 1 redraws every cascade every frame; with n, cascade 1 is redrawn every n frames, cascade 2 every 2n
    /// and cascade 3 every 4n (at most every 8), on different frames. The first cascade, which holds the shadows next to
    /// the camera, is always current. See <see cref="WebGpuViewOptions.ShadowCascadeInterval"/>.
    /// </summary>
    public int ShadowCascadeInterval { get; init; } = 1;

    /// <summary>
    /// The angle in degrees the cascade shadow light may turn before its shadow maps follow (0: at once). See
    /// <see cref="WebGpuViewOptions.ShadowLightStep"/>.
    /// </summary>
    public float ShadowLightStep { get; init; }

    /// <summary>
    /// Animated casters (skinned, morphed or swaying in the wind) farther than this from the camera, in metres, cast no
    /// shadow (0: no limit). See <see cref="MobileQuality.DynamicShadowDistance"/>.
    /// </summary>
    public float DynamicShadowDistance { get; init; }

    /// <summary>
    /// A one-line summary for overlays and logs, e.g. <c>mobile, MSAA 4, shadows 1024 x2, bloom 4, AO medium, f32, dynamic
    /// 50-100%, canvas ratio down to 1, local shadows 2 spot x512 1 point x256 PCF 4, 8 lights per pixel</c>. The local
    /// shadow, light and terrain parts appear only when they differ from the desktop defaults.
    /// </summary>
    public string Summary =>
        $"{(DeviceClass == DeviceClass.Mobile ? "mobile" : "desktop")}, MSAA {SampleCount}, shadows {ShadowMapSize} x{MaxShadowCascades}, bloom {BloomMips}, "
        + $"AO {AmbientOcclusion.ToString().ToLowerInvariant()}, {(HalfPrecision ? "f16" : "f32")}"
        + (DynamicResolution is { } d ? FormattableString.Invariant($", dynamic {d.MinScale * 100:0}-{d.MaxScale * 100:0}%, canvas ratio down to {d.MinPixelRatio:0.##}") : "")
        + (LimitsLocalShadows ? $", local shadows {MaxSpotShadows} spot{Size(MaxSpotShadowMapSize)} {MaxPointShadows} point{Size(MaxPointShadowMapSize)} PCF {LocalShadowTaps}" : "")
        + (MaxLightsPerPixel > 0 ? $", {MaxLightsPerPixel} lights per pixel" : "")
        + (GpuCulling ? ", GPU culling" : "")
        + (FogSteps != 32 ? $", fog {FogSteps} steps" : "")
        + (FogScale > 1 ? $", fog 1/{FogScale}" : "")
        + (ShadowCascadeInterval > 1 ? $", far cascades every {ShadowCascadeInterval} frames" : "")
        + (DynamicShadowDistance > 0 ? FormattableString.Invariant($", animated casters within {DynamicShadowDistance:0.#} m") : "")
        + (TerrainQuality != TerrainQuality.High ? $", terrain {TerrainQuality.ToString().ToLowerInvariant()}" : "")
        + (SkyQuality != SkyQuality.High ? $", sky {SkyQuality.ToString().ToLowerInvariant()}" : "");

    // The local shadow choices differ from the desktop defaults.
    private bool LimitsLocalShadows => MaxSpotShadows < SpotShadowPlanner.MaxSpotShadows || MaxPointShadows < PointShadowPlanner.MaxPointShadows
        || MaxSpotShadowMapSize > 0 || MaxPointShadowMapSize > 0 || LocalShadowTaps != 16;

    private static string Size(int texels) => texels > 0 ? $" x{texels}" : "";
}
