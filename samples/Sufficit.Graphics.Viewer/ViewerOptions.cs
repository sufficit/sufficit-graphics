using System.Globalization;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Viewer;

/// <summary>
/// The renderer options of the viewer's query, shared by the main-thread page and the worker host (<c>worker=1</c>), so both
/// paths start the renderer with the same <see cref="WebGpuViewOptions"/>. Read once, before the renderer is created.
/// </summary>
internal static class ViewerOptions
{
    /// <summary>The query of a page address as keys and unescaped values (a key without <c>=</c> has an empty value).</summary>
    public static Dictionary<string, string> ParseQuery(string uri) =>
        new Uri(uri).Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Split('=', 2)).ToDictionary(p => Uri.UnescapeDataString(p[0]), p => p.Length > 1 ? Uri.UnescapeDataString(p[1]) : "");

    /// <summary>Applies the query's quality, cost and debugging options to <paramref name="options"/>.</summary>
    public static void Apply(WebGpuViewOptions options, IReadOnlyDictionary<string, string> query)
    {
        var invariant = CultureInfo.InvariantCulture;
        options.Ground = query.GetValueOrDefault("preset") != "fidelity";
        if (int.TryParse(query.GetValueOrDefault("msaa"), out var samples)) options.SampleCount = samples;
        // dpr=<n>: the largest device pixel ratio the canvas renders at (0: the screen's own; WebGpuViewOptions.MaxPixelRatio).
        if (float.TryParse(query.GetValueOrDefault("dpr"), NumberStyles.Float, invariant, out var dpr)) options.MaxPixelRatio = options.Mobile!.MaxPixelRatio = dpr;
        // GPU time per pass (timestamp queries when the adapter has them); gputiming=0 turns it off.
        options.GpuTiming = query.GetValueOrDefault("gputiming") != "0";
        // Quality (C23): device=desktop|mobile forces the device class (WebGpuViewOptions.DeviceClass); f16=0|1 half precision
        // on either class; dynres=0 turns dynamic resolution off, dynres=<ms> holds that frame time on either class;
        // shadowsize=<texels> the directional shadow map size on either class. The fidelity preset renders the Render
        // Fidelity scenario exactly: no mobile profile, no f16, no dynamic resolution.
        if (Enum.TryParse<DeviceClass>(query.GetValueOrDefault("device"), true, out var deviceClass)) options.DeviceClass = deviceClass;
        if (query.GetValueOrDefault("f16") is "0" or "1") options.HalfPrecision = options.Mobile!.HalfPrecision = query["f16"] == "1";
        if (query.GetValueOrDefault("dynres") == "0") options.DynamicResolution = options.Mobile!.DynamicResolution = null;
        else if (double.TryParse(query.GetValueOrDefault("dynres"), NumberStyles.Float, invariant, out var target))
            options.DynamicResolution = options.Mobile!.DynamicResolution = new DynamicResolution { TargetFrameTime = target };
        // minscale=<n>: the smallest render scale dynamic resolution goes down to (DynamicResolution.MinScale, default 0.5; C25).
        if (float.TryParse(query.GetValueOrDefault("minscale"), NumberStyles.Float, invariant, out var minScale))
            foreach (var dynamic in new[] { options.DynamicResolution, options.Mobile?.DynamicResolution })
                if (dynamic is not null) dynamic.MinScale = minScale;
        // minratio=<n>: the smallest canvas pixel ratio dynamic resolution reduces the canvas to (DynamicResolution.MinPixelRatio,
        // C24); a value at or above the canvas's ratio keeps the canvas at its full size.
        if (float.TryParse(query.GetValueOrDefault("minratio"), NumberStyles.Float, invariant, out var minRatio))
            foreach (var dynamic in new[] { options.DynamicResolution, options.Mobile?.DynamicResolution })
                if (dynamic is not null) dynamic.MinPixelRatio = minRatio;
        if (int.TryParse(query.GetValueOrDefault("shadowsize"), out var shadowSize)) options.ShadowMapSize = options.Mobile!.ShadowMapSize = shadowSize;
        if (query.GetValueOrDefault("msaa") is { } msaa && int.TryParse(msaa, out var mobileSamples)) options.Mobile!.SampleCount = mobileSamples;
        if (int.TryParse(query.GetValueOrDefault("fogsteps"), out var fogSteps) && fogSteps is 8 or 16 or 32)
            options.FogSteps = fogSteps;
        if (int.TryParse(query.GetValueOrDefault("fogscale"), out var fogScale) && fogScale is 1 or 2) options.FogScale = fogScale;
        // Local shadows (C25): taps=4|16 the spot and point-light filter taps on either class; sshadows=, pshadows=,
        // sshadowsize= and pshadowsize= also replace the mobile caps, so the value is the budget or size on either class.
        if (int.TryParse(query.GetValueOrDefault("taps"), out var taps)) options.LocalShadowTaps = options.Mobile!.LocalShadowTaps = taps;
        if (int.TryParse(query.GetValueOrDefault("sshadows"), out var spotCap)) options.Mobile!.SpotShadows = spotCap;
        if (int.TryParse(query.GetValueOrDefault("pshadows"), out var pointCap)) options.Mobile!.PointShadows = pointCap;
        if (int.TryParse(query.GetValueOrDefault("sshadowsize"), out var spotSize)) options.Mobile!.SpotShadowMapSize = spotSize;
        if (int.TryParse(query.GetValueOrDefault("pshadowsize"), out var pointSize)) options.Mobile!.PointShadowMapSize = pointSize;
        // Shadow cost with animated casters (C32), on either class: cascadeinterval=<frames> between redraws of the far
        // cascades, lightstep=<degrees> the sun may turn before the cascades follow, dynshadow=<m> past which animated casters
        // cast no shadow (0: no limit).
        if (int.TryParse(query.GetValueOrDefault("cascadeinterval"), out var cascadeInterval))
            options.ShadowCascadeInterval = options.Mobile!.ShadowCascadeInterval = cascadeInterval;
        if (float.TryParse(query.GetValueOrDefault("lightstep"), invariant, out var lightStep))
            options.ShadowLightStep = options.Mobile!.ShadowLightStep = lightStep;
        if (float.TryParse(query.GetValueOrDefault("dynshadow"), invariant, out var dynamicShadow))
            options.DynamicShadowDistance = options.Mobile!.DynamicShadowDistance = dynamicShadow;
        // terrainq=high|medium|low: how much of a layered terrain material is shaded on either class (TerrainQuality, C31).
        if (Enum.TryParse<TerrainQuality>(query.GetValueOrDefault("terrainq"), true, out var terrainQuality))
            options.TerrainQuality = options.Mobile!.TerrainQuality = terrainQuality;
        // skyq=high|medium|low: how finely the procedural sky is evaluated into its environment on either class (SkyQuality, C33).
        if (Enum.TryParse<SkyQuality>(query.GetValueOrDefault("skyq"), true, out var skyQuality))
            options.SkyQuality = options.Mobile!.SkyQuality = skyQuality;
        // maxlights=<n>: the most lights shaded per pixel on either class (0: no limit; MobileQuality.MaxLightsPerPixel and
        // SceneLighting.MaxLightsPerPixel).
        if (int.TryParse(query.GetValueOrDefault("maxlights"), out var maxLights)) options.Mobile!.MaxLightsPerPixel = maxLights;
        if (query.GetValueOrDefault("preset") == "fidelity") (options.Mobile, options.HalfPrecision, options.DynamicResolution) = (null, false, null);
        // labels=1: GPU object labels and pass debug groups (for validation messages and capture tools).
        options.Labels = query.GetValueOrDefault("labels") == "1";
        // budget=<MiB>: report MemoryBudgetExceeded when the GPU memory estimate goes above it.
        if (long.TryParse(query.GetValueOrDefault("budget"), out var budget)) options.MemoryBudget = budget * 1048576;
    }
}
