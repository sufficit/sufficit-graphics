using System.Numerics;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.WebGpu;

/// <summary>Default lighting (hemispheric sky/ground plus a sun, used when the scene has no lights) and shadow settings.</summary>
public sealed class SceneLighting
{
    /// <summary>Direction the sun light travels (not normalised).</summary>
    public Vector3 SunDirection { get; set; } = new(-.4f, -1, -.6f);
    /// <summary>Linear sun colour.</summary>
    public Vector3 SunColor { get; set; } = Vector3.One;
    /// <summary>Sun intensity.</summary>
    public float SunIntensity { get; set; } = 2.2f;
    /// <summary>Linear sky colour of the hemispheric light.</summary>
    public Vector3 SkyColor { get; set; } = Vector3.One;
    /// <summary>Linear ground colour of the hemispheric light.</summary>
    public Vector3 GroundColor { get; set; } = new(.25f, .24f, .22f);
    /// <summary>Hemispheric intensity.</summary>
    public float HemisphereIntensity { get; set; } = .9f;
    /// <summary>Exposure multiplier before gamma.</summary>
    public float Exposure { get; set; } = 1;
    /// <summary>
    /// Image-based lighting source; the default is the procedural neutral studio. Null falls back to the
    /// hemispheric sky/ground. Call <c>WebGpuRenderer.SetEnvironmentAsync</c> after changing it at runtime.
    /// </summary>
    public EnvironmentMap? Environment { get; set; } = EnvironmentMap.Neutral();
    /// <summary>Multiplier of the image-based lighting.</summary>
    public float EnvironmentIntensity { get; set; } = 1;
    /// <summary>Rotation of the environment around +Y, in radians.</summary>
    public float EnvironmentRotation { get; set; }
    /// <summary>Show the environment as the background (skybox) instead of <see cref="Background"/>.</summary>
    public bool ShowEnvironment { get; set; }
    /// <summary>
    /// A procedural sky (C27), or null (the default) for <see cref="Environment"/> and the sun properties. While set, the sky
    /// replaces the environment map (image-based lighting and, with <see cref="WebGpu.Sky.ShowBackground"/>, the background),
    /// its sun or moon replaces the default sun (<see cref="SunDirection"/>, <see cref="SunColor"/>, <see cref="SunIntensity"/>;
    /// it stays lit when the scene has only point and spot lights, and a scene directional light still replaces it), and
    /// its exposure adaptation multiplies <see cref="Exposure"/>. <see cref="EnvironmentIntensity"/> and
    /// <see cref="EnvironmentRotation"/> do not apply to it. Setting it back to null restores those properties as they were.
    /// </summary>
    public Sky? Sky { get; set; }
    /// <summary>Background colour in display (sRGB) space.</summary>
    public Vector3 Background { get; set; } = new(.06f, .07f, .09f);
    /// <summary>Highlight compression; glTF light units (candela, lux) need it for bright scenes.</summary>
    public ToneMapping ToneMapping { get; set; } = ToneMapping.KhronosPbrNeutral;
    /// <summary>Display gamma.</summary>
    public float Gamma { get; set; } = 2.2f;
    /// <summary>
    /// Cast shadows: cascades from the first directional light (or the default sun), plus perspective shadows for up to
    /// <see cref="SpotShadows"/> spot lights and cube shadows for up to <see cref="PointShadows"/> point lights.
    /// </summary>
    public bool Shadows { get; set; } = true;
    /// <summary>Bloom intensity added before tone mapping (0 disables the bloom passes).</summary>
    public float Bloom { get; set; } = .05f;
    /// <summary>Linear luminance above which pixels bloom (1 is a white surface under typical light).</summary>
    public float BloomThreshold { get; set; } = 1.5f;
    /// <summary>How much the wide bloom levels add to the narrow ones (0.5 tight glow, 1 wide haze).</summary>
    public float BloomScatter { get; set; } = .75f;
    /// <summary>
    /// Sharpening of the opaque scene in the output pass, 0 (off, the default, at no cost) to 1. It adds the difference
    /// between a pixel and its four neighbours, before fog, bloom and tone mapping.
    /// </summary>
    public float Sharpness { get; set; }
    /// <summary>
    /// Depth of field of the opaque scene in the output pass, 0 (off, the default, at no cost) to 1: surfaces nearer or
    /// farther than <see cref="FocusDistance"/> blur, by up to 1.5% of the image height. The sky and what is drawn over it stay sharp.
    /// </summary>
    public float DepthOfField { get; set; }
    /// <summary>View depth in focus, in metres; 0 (the default) follows the camera's target.</summary>
    public float FocusDistance { get; set; }
    /// <summary>Screen-space ambient occlusion strength, 0 (off) to 1.</summary>
    public float AmbientOcclusion { get; set; } = .6f;
    /// <summary>World radius sampled by the ambient occlusion, in metres.</summary>
    public float AmbientOcclusionRadius { get; set; } = .6f;
    /// <summary>
    /// Resolution and sample count of the ambient occlusion pass. <see cref="AmbientOcclusionQuality.Automatic"/> (the
    /// default) renders it at half resolution on mobile GPUs, where it cost more than the whole opaque pass, and at full
    /// resolution elsewhere.
    /// </summary>
    public AmbientOcclusionQuality AmbientOcclusionQuality { get; set; }
    /// <summary>Cascades for directional-light shadows (1 to 4).</summary>
    public int ShadowCascades { get; set; } = 3;
    /// <summary>
    /// Width of the transition between two cascades, as a fraction of the nearer cascade's depth range (0 is a hard
    /// switch). The last cascade fades out over the same fraction before <see cref="ShadowDistance"/>.
    /// </summary>
    public float ShadowCascadeBlend { get; set; } = .15f;
    /// <summary>
    /// Point lights that get cube shadows (0 to 4). The renderer picks the strongest ones on screen, by intensity over the
    /// squared distance to the camera.
    /// </summary>
    public int PointShadows { get; set; } = 2;
    /// <summary>
    /// Spot lights that get shadows (0 to 8), one map layer each. The renderer picks the strongest ones whose cone reaches
    /// the screen, by intensity over the squared distance to the camera.
    /// </summary>
    public int SpotShadows { get; set; } = 4;
    /// <summary>Resolution of each spot-light shadow map in texels.</summary>
    public int SpotShadowMapSize { get; set; } = 1024;
    /// <summary>Resolution of each point-light shadow face in texels.</summary>
    public int PointShadowMapSize { get; set; } = 512;
    /// <summary>
    /// Transmissive materials (KHR_materials_transmission, with volume attenuation) cast coloured, partial shadows: the light
    /// they let through is kept in a colour layer per shadow pass instead of blocking it like a depth caster. Off: they cast
    /// no shadow.
    /// </summary>
    public bool TransmissiveShadows { get; set; } = true;
    /// <summary>Resolution of each transmissive shadow layer in texels (rounded up to a multiple of 64, 64 to 2048).</summary>
    public int TransmissiveShadowMapSize { get; set; } = 512;
    /// <summary>
    /// Reuse a shadow map layer while nothing it shows changed (default true): a cascade, spot or point-light face is drawn
    /// again only when its light projection or one of its casters changed (moved, shown or hidden, another mesh or material,
    /// skinned or morphed pose, swaying in the wind), or after a scene or material change. A static scene draws its shadow
    /// maps once. The image is the same either way; turn it off to measure the cost of the shadow passes.
    /// </summary>
    public bool ShadowMapCaching { get; set; } = true;
    /// <summary>
    /// The most point and spot lights shaded per pixel (per light cluster), 0 (the default) for no limit. Where more lights
    /// overlap, each cluster keeps the most significant (peak intensity over the squared distance to the cluster), chosen in
    /// C#. The renderer's quality may set a smaller limit (<see cref="MobileQuality.MaxLightsPerPixel"/>); the smaller wins.
    /// A dropped light can leave a visible cluster edge where it was weak but not negligible.
    /// </summary>
    public int MaxLightsPerPixel { get; set; }
    /// <summary>Distance from the camera covered by directional-light shadows, in metres.</summary>
    public float ShadowDistance { get; set; } = 80;
    /// <summary>Shadow map resolution in texels.</summary>
    public int ShadowMapSize { get; set; } = 2048;
    /// <summary>Constant depth bias in light clip space.</summary>
    public float ShadowBias { get; set; } = .002f;
    /// <summary>Offset along the normal in world units, scaled by the texel size.</summary>
    public float ShadowNormalBias { get; set; } = 1.5f;

    /// <summary>
    /// Shows a material, geometry or lighting channel instead of the lit image (see <see cref="WebGpu.DebugView"/>). It is one
    /// word of the frame globals, read by the same WGSL in the browser and the native renderer, and costs nothing when
    /// <see cref="DebugView.None"/>.
    /// </summary>
    public DebugView DebugView { get; set; }

    /// <summary>
    /// True when <paramref name="view"/> shows a value rather than light: the output pass then copies the scene target
    /// without tone mapping, fog, ambient occlusion or bloom.
    /// </summary>
    internal static bool IsRawDebugView(DebugView view) => view is not (DebugView.None or DebugView.DirectOnly or DebugView.IblOnly
        or DebugView.SunUnshadowed or DebugView.AmbientUnsampled);

    // The sky's per-frame state; only allocated once a sky is set.
    private SkyState? _sky;
    internal SkyState? SkyState => Sky is null ? null : _sky;

    /// <summary>Environments generated from <see cref="Sky"/> by this lighting so far (telemetry; 0 without a sky).</summary>
    public int SkyEnvironments => _sky?.Generations ?? 0;
    /// <summary>C# time of the last sky environment generation in milliseconds (the model and the map, before the upload).</summary>
    public double SkyGenerationMs => _sky?.LastGenerationMs ?? 0;
    /// <summary>C# time the sky takes per frame (positions, light and the generation steps spread over frames), smoothed, in milliseconds.</summary>
    public double SkyFrameMs => _sky?.FrameMs ?? 0;

    /// <summary>The environment the renderer must have on the GPU: the sky's generated map while a sky is set.</summary>
    internal EnvironmentMap? CurrentEnvironment => Sky is not null && _sky?.Environment is { } sky ? sky : Environment;

    /// <summary>
    /// Advances the sky by a frame (positions, light, exposure; a new environment when due). <paramref name="exact"/>
    /// generates without the throttle (offscreen renders, the first frame of a load); <paramref name="quality"/> sizes the
    /// generated environment (the renderer's <see cref="RenderQuality.SkyQuality"/>).
    /// </summary>
    internal void AdvanceSky(double seconds, bool exact, SkyQuality quality = SkyQuality.High)
    {
        if (Sky is not { } sky) return;
        (_sky ??= new SkyState()).Advance(sky, seconds, exact, quality);
    }

    /// <summary>
    /// Whether the default sun (or the sky's key light) lights the frame: without scene lights, or with only point and spot
    /// lights while a sky is set.
    /// </summary>
    internal bool UsesDefaultSun(int directional, int local) => directional == 0 && (local == 0 || SkyState is not null);

    /// <summary>The default sun has light to give.</summary>
    internal bool HasDefaultSun => SkyState is { } sky ? sky.KeyRadiance != Vector3.Zero : SunIntensity > 0;
    /// <summary>Direction the default sun's light travels (normalised).</summary>
    internal Vector3 DefaultSunDirection => SkyState is { } sky ? sky.KeyDirection : Vector3.Normalize(SunDirection);
    /// <summary>Colour times intensity of the default sun.</summary>
    internal Vector3 DefaultSunRadiance => SkyState is { } sky ? sky.KeyRadiance : SunColor * SunIntensity;
    /// <summary>The exposure of this frame (with the sky's adaptation).</summary>
    internal float FrameExposure => Exposure * (SkyState?.ExposureScale ?? 1);
    /// <summary>The background shows the environment (or the sky).</summary>
    internal bool ShowsEnvironment => SkyState is not null ? Sky!.ShowBackground : ShowEnvironment;
    /// <summary>Multiplier of the image-based lighting this frame.</summary>
    internal float FrameEnvironmentIntensity => SkyState is not null ? 1 : EnvironmentIntensity;
    /// <summary>Rotation of the environment this frame.</summary>
    internal float FrameEnvironmentRotation => SkyState is not null ? 0 : EnvironmentRotation;

    // Filled by the renderer once the environment is on the GPU.
    internal Vector3[]? EnvironmentSH { get; set; }
    internal int EnvironmentMipLevels { get; set; }

    /// <summary>
    /// Matches the Khronos glTF Render Fidelity scenes: neutral environment only (no sun, no shadows),
    /// the harness's own display transform (<see cref="ToneMapping.AcesGamma22"/> at exposure 1/0.6, which its Blender Cycles
    /// script applies to the linear render), no bloom or ambient occlusion, black background.
    /// </summary>
    public void UseFidelityPreset()
    {
        Environment ??= EnvironmentMap.Neutral();
        SunIntensity = 0;
        Shadows = false;
        // The generator's test/renderers/blender-cycles/render.py renders linear EXR, multiplies by 1/0.6, applies the
        // three.js ACES fit, then pow(clip(c, 0, 0.9999), 1/2.2) and truncates to 8 bits: an unlit (1, 0.22, 0) becomes
        // exactly (239, 150, 38). The sRGB curve gave (240, 152, 34); the full suite gains 0.25 dB with the exact encode.
        ToneMapping = ToneMapping.AcesGamma22;
        Exposure = 1 / .6f;
        Background = Vector3.Zero;
        // The references have no screen-space effects; bloom would also bleed the background into the model.
        Bloom = 0;
        AmbientOcclusion = 0;
    }
}
