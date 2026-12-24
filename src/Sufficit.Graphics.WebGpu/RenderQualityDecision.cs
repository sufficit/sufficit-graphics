namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// The one place that turns options and adapter facts into a <see cref="RenderQuality"/>: the device class (from
/// <see cref="WebGpuViewOptions.DeviceClass"/> or the adapter description), then the desktop options as they are or
/// <see cref="WebGpuViewOptions.Mobile"/> in their place. Half precision also needs the adapter's <c>shader-f16</c>.
/// </summary>
internal static class RenderQualityDecision
{
    /// <summary>The WebGPU feature half precision needs.</summary>
    internal const string ShaderF16 = "shader-f16";

    /// <summary>The WebGPU feature GPU culling needs (indirect draws that start at a region of the instance list).</summary>
    internal const string IndirectFirstInstance = "indirect-first-instance";

    /// <summary>Desktop bloom mip levels (header word 22 when bloom is on).</summary>
    internal const int DesktopBloomMips = 6;

    internal static RenderQuality Decide(WebGpuViewOptions options, string? adapter, IReadOnlyCollection<string>? features)
    {
        var mobileClass = options.DeviceClass == DeviceClass.Mobile
            || (options.DeviceClass == DeviceClass.Automatic && OcclusionSettings.IsMobileAdapter(adapter));
        var f16 = features is not null && features.Contains(ShaderF16);
        var culling = options.GpuCulling && features is not null && features.Contains(IndirectFirstInstance);
        if (mobileClass && options.Mobile is { } m)
            return new RenderQuality(DeviceClass.Mobile, m.SampleCount == 1 ? 1 : 4, Math.Max(16, m.ShadowMapSize), Math.Clamp(m.MaxShadowCascades, 1, CascadeShadows.MaxCascades),
                Math.Clamp(m.BloomMips, 1, DesktopBloomMips), m.MaxPixelRatio, Concrete(m.AmbientOcclusion, AmbientOcclusionQuality.Medium),
                m.HalfPrecision && f16, Valid(m.DynamicResolution))
            {
                MaxSpotShadows = Math.Clamp(m.SpotShadows, 0, SpotShadowPlanner.MaxSpotShadows),
                MaxPointShadows = Math.Clamp(m.PointShadows, 0, PointShadowPlanner.MaxPointShadows),
                MaxSpotShadowMapSize = m.SpotShadowMapSize > 0 ? Math.Max(16, m.SpotShadowMapSize) : 0,
                MaxPointShadowMapSize = m.PointShadowMapSize > 0 ? Math.Max(16, m.PointShadowMapSize) : 0,
                LocalShadowTaps = WgslShaders.LocalShadowTaps(m.LocalShadowTaps),
                FogSteps = m.FogSteps ?? options.FogSteps,
                FogScale = m.FogScale ?? options.FogScale,
                MaxLightsPerPixel = Math.Clamp(m.MaxLightsPerPixel, 0, LightClusters.MaxPerCluster),
                GpuCulling = culling,
                TerrainQuality = m.TerrainQuality,
                SkyQuality = m.SkyQuality,
                ShadowCascadeInterval = Math.Clamp(m.ShadowCascadeInterval, 1, CascadeShadows.MaxInterval),
                ShadowLightStep = Math.Max(0, m.ShadowLightStep),
                DynamicShadowDistance = Math.Max(0, m.DynamicShadowDistance),
            };
        return new RenderQuality(mobileClass ? DeviceClass.Mobile : DeviceClass.Desktop, options.SampleCount == 1 ? 1 : 4, options.ShadowMapSize,
            CascadeShadows.MaxCascades, DesktopBloomMips, options.MaxPixelRatio,
            mobileClass ? AmbientOcclusionQuality.Medium : AmbientOcclusionQuality.High, options.HalfPrecision && f16, Valid(options.DynamicResolution))
        {
            LocalShadowTaps = WgslShaders.LocalShadowTaps(options.LocalShadowTaps),
            FogSteps = options.FogSteps,
            FogScale = options.FogScale,
            GpuCulling = culling,
            TerrainQuality = options.TerrainQuality,
            SkyQuality = options.SkyQuality,
            ShadowCascadeInterval = Math.Clamp(options.ShadowCascadeInterval, 1, CascadeShadows.MaxInterval),
            ShadowLightStep = Math.Max(0, options.ShadowLightStep),
            DynamicShadowDistance = Math.Max(0, options.DynamicShadowDistance),
        };
    }

    /// <summary>
    /// The native renderer's quality: its options as they are (it renders at the size it is given, without a mobile
    /// profile or dynamic resolution), and automatic ambient occlusion by device class.
    /// </summary>
    internal static RenderQuality Native(string adapter, int sampleCount, int shadowMapSize, bool halfPrecision, bool gpuCulling = false)
    {
        var mobile = OcclusionSettings.IsMobileAdapter(adapter);
        return new RenderQuality(mobile ? DeviceClass.Mobile : DeviceClass.Desktop, sampleCount == 1 ? 1 : 4, shadowMapSize, CascadeShadows.MaxCascades,
            DesktopBloomMips, 0, mobile ? AmbientOcclusionQuality.Medium : AmbientOcclusionQuality.High, halfPrecision, null) { GpuCulling = gpuCulling };
    }

    /// <summary>The optional device features the executor asks for, as C# decided them (the adapter has each one).</summary>
    internal static string[] Features(WebGpuViewOptions applied) => (applied.HalfPrecision, applied.GpuCulling) switch
    {
        (true, true) => [ShaderF16, IndirectFirstInstance],
        (true, false) => [ShaderF16],
        (false, true) => [IndirectFirstInstance],
        _ => [],
    };

    /// <summary>The options the executor is created with: <paramref name="options"/> with the quality's values in place.</summary>
    internal static WebGpuViewOptions Apply(WebGpuViewOptions options, RenderQuality quality)
    {
        var applied = options.Clone();
        applied.SampleCount = quality.SampleCount;
        applied.ShadowMapSize = quality.ShadowMapSize;
        applied.MaxPixelRatio = quality.MaxPixelRatio;
        applied.HalfPrecision = quality.HalfPrecision;
        applied.DynamicResolution = quality.DynamicResolution;
        applied.LocalShadowTaps = quality.LocalShadowTaps;
        applied.FogSteps = quality.FogSteps;
        applied.FogScale = quality.FogScale;
        applied.GpuCulling = quality.GpuCulling;
        return applied;
    }

    private static AmbientOcclusionQuality Concrete(AmbientOcclusionQuality quality, AmbientOcclusionQuality fallback) =>
        quality == AmbientOcclusionQuality.Automatic ? fallback : quality;

    // Dynamic resolution with a usable range, or none.
    private static DynamicResolution? Valid(DynamicResolution? settings)
    {
        if (settings is null || settings.TargetFrameTime <= 0) return null;
        var max = Math.Clamp(settings.MaxScale, .1f, 1);
        var min = Math.Clamp(settings.MinScale, .1f, max);
        return new DynamicResolution
        {
            TargetFrameTime = settings.TargetFrameTime, HoldRefresh = settings.HoldRefresh, MinScale = min, MaxScale = max, Step = Math.Clamp(settings.Step, .01f, 1),
            MinPixelRatio = Math.Max(.25f, settings.MinPixelRatio)
        };
    }
}
