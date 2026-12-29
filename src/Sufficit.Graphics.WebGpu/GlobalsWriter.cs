using System.Numerics;
using static Sufficit.Graphics.WebGpu.PacketWords;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Writes a globals block (camera, directional lights, shadow and cluster parameters, IBL, weather) at the offsets of
/// <see cref="GlobalsLayout"/>, which also generates the WGSL struct. The main view and the mirror each get one.
/// </summary>
internal sealed class GlobalsWriter(FrameScene scene, FrameLights frameLights)
{
    /// <summary>Writes one globals block for a view.</summary>
    internal void Write(Span<float> g, Matrix4x4 viewProj, Vector3 cameraPosition, SceneLighting lighting, ShadowSetup shadow,
        bool shadowsDrawn, List<PointShadow> pointShadows, List<SpotShadow> spotShadows, (uint Scale, uint Samples) occlusion, LocalShadowBudget budget, uint fogScale = 0, float focusDistance = 0)
    {
        var lights = frameLights.Directional;
        PacketWords.Write(g.Slice(GlobalsLayout.ViewProj, 16), viewProj);
        Set(g, GlobalsLayout.CameraPos, new Vector4(cameraPosition, 1));
        var ibl = lighting.EnvironmentSH is not null && lighting.DebugView != DebugView.AmbientUnsampled;
        // Without scene lights: the default sun and the hemisphere (unless image-based lighting replaces it).
        var unlit = lights.Count == 0 && frameLights.Local.Count == 0;
        var hemi = unlit && !ibl ? lighting.HemisphereIntensity : 0;
        Set(g, GlobalsLayout.SkyColor, new Vector4(lighting.SkyColor * hemi, (float)lighting.ToneMapping));
        Set(g, GlobalsLayout.GroundColor, new Vector4(lighting.GroundColor * hemi, 0));

        var count = 0;
        if (lighting.UsesDefaultSun(lights.Count, frameLights.Local.Count) && lighting.HasDefaultSun)
        {
            WriteLight(g.Slice(GlobalsLayout.Lights, GlobalsLayout.Light), 0, Vector3.Zero, lighting.DefaultSunDirection, 0, lighting.DefaultSunRadiance, 0, 0);
            count = 1;
        }
        for (var i = 0; i < lights.Count; i++)
        {
            var light = lights[i].Light!;
            var world = scene.World(lights[i]);
            var direction = Vector3.Normalize(Vector3.TransformNormal(-Vector3.UnitZ, world));
            WriteLight(g.Slice(GlobalsLayout.Lights + count * GlobalsLayout.Light, GlobalsLayout.Light), (int)light.Kind, world.Translation, direction, 0,
                light.Color * light.Intensity, 0, 0);
            count++;
        }
        Set(g, GlobalsLayout.SpotShadowParams, new Vector4(spotShadows.Count, 0, 1f / budget.SpotSize, 0));
        Set(g, GlobalsLayout.LocalShadowBias, new Vector4(FrameBuilder.LocalShadowDepthBias, FrameBuilder.LocalShadowSlopeBias, lighting.ShadowNormalBias,
            FrameBuilder.LocalShadowFilterRadius));
        for (var s = 0; s < spotShadows.Count; s++) PacketWords.Write(g.Slice(GlobalsLayout.SpotShadows + s * 16, 16), spotShadows[s].Matrix);
        Set(g, GlobalsLayout.PointShadowParams, new Vector4(pointShadows.Count, 0, 1f / budget.PointSize,
            PointShadowPlanner.PointTexelPerMetre(budget.PointSize)));
        for (var p = 0; p < pointShadows.Count; p++)
            for (var f = 0; f < 6; f++) PacketWords.Write(g.Slice(GlobalsLayout.PointShadows + (p * 6 + f) * 16, 16), pointShadows[p].Faces[f]);
        Set(g, GlobalsLayout.Params, new Vector4(lighting.FrameExposure, 1 / lighting.Gamma, count, shadow.LightIndex));
        frameLights.WriteClusterGlobals(g, clustered: true);

        // The shadow matrix of the pass is cascade 0 here; each cascade's globals copy overrides it.
        var enabled = shadow.Enabled && shadowsDrawn;
        var cascades = enabled ? shadow.Matrices.Length : 0;
        if (enabled) PacketWords.Write(g.Slice(GlobalsLayout.ShadowViewProj, 16), shadow.Matrices[0]);
        Set(g, GlobalsLayout.ShadowParams, new Vector4(lighting.ShadowBias, cascades, 1f / lighting.ShadowMapSize, enabled ? 1 : 0));
        Set(g, GlobalsLayout.Ao, new Vector4(lighting.AmbientOcclusion, lighting.AmbientOcclusionRadius, occlusion.Scale, occlusion.Samples));
        Set(g, GlobalsLayout.Bloom, new Vector4(lighting.Bloom, lighting.BloomThreshold, .5f, lighting.BloomScatter));
        for (var i = 0; i < cascades; i++)
        {
            PacketWords.Write(g.Slice(GlobalsLayout.Cascades + i * 16, 16), shadow.Matrices[i]);
            Set(g, GlobalsLayout.CascadeInfo + i * 4, new Vector4(shadow.Splits[i], lighting.ShadowNormalBias * shadow.TexelWorld[i], shadow.Bands[i], 0));
        }

        Set(g, GlobalsLayout.Clear, new Vector4(lighting.Background, lighting.ShowsEnvironment ? 1 : 0));
        Set(g, GlobalsLayout.Debug, new Vector4((int)lighting.DebugView,
            lighting.DebugView == DebugView.Overdraw ? 2 : SceneLighting.IsRawDebugView(lighting.DebugView) ? 1 : 0, Math.Clamp(lighting.Sharpness, 0, 1),
            Math.Clamp(lighting.DepthOfField, 0, 1)));
        Set(g, GlobalsLayout.Ibl, new Vector4(lighting.FrameEnvironmentIntensity, Math.Max(0, lighting.EnvironmentMipLevels - 1), ibl ? 1 : 0,
            lighting.FrameEnvironmentRotation));
        var sky = g.Slice(GlobalsLayout.Sky, 24);
        if (lighting.SkyState is { } state) state.Write(sky);
        else sky.Clear();
        if (lighting.EnvironmentSH is { } sh)
            for (var k = 0; k < 9; k++) Set(g, GlobalsLayout.Sh + k * 4, new Vector4(sh[k], 0));
        PacketWords.Write(g.Slice(GlobalsLayout.InverseViewProj, 16), Matrix4x4.Invert(viewProj, out var inverseViewProj) ? inverseViewProj : Matrix4x4.Identity);

        // The clip plane is disabled in the main pass; the mirror pass overrides it.
        var weather = scene.Source.Weather;
        Set(g, GlobalsLayout.Wind, new Vector4(weather.Wind.Direction * weather.Wind.Speed, (float)(weather.Time % 3600)));
        Set(g, GlobalsLayout.WindParams, new Vector4(weather.Wind.Gustiness, weather.Wind.GustFrequency, 0, 0));
        Set(g, GlobalsLayout.Weather, new Vector4(weather.Rain, weather.Wetness, FrameBuilder.RainDrops(weather.Rain), 9));
        Set(g, GlobalsLayout.Fog, new Vector4(weather.FogColor, weather.FogDensity));
        Set(g, GlobalsLayout.FogParams, new Vector4(weather.Anisotropy, weather.FogHeightFalloff, fogScale, focusDistance));
        Set(g, GlobalsLayout.ClipPlane, Vector4.Zero);
        var presses = scene.Source.Presses;
        var pressed = Math.Min(presses.Count, Effects.GroundPress.Max);
        Set(g, GlobalsLayout.PressParams, scene.Source.GroundCoverCenter is { } center
            ? new Vector4(pressed, center.X, center.Z, 1) : new Vector4(pressed, 0, 0, 0));
        for (var i = 0; i < Effects.GroundPress.Max; i++)
            Set(g, GlobalsLayout.Presses + i * 4, i < pressed ? PackPress(presses[i]) : Vector4.Zero);
    }

    /// <summary>A ground press: position, then the load in 1/255 steps (integer part) and the heading in turns (fraction).</summary>
    internal static Vector4 PackPress(Effects.GroundPress press)
    {
        var turns = press.Heading / MathF.Tau;
        turns -= MathF.Floor(turns);
        // Stay clear of 1, which would carry into the load.
        return new(press.Position, MathF.Round(Math.Clamp(press.Load, 0, 1) * 255) + Math.Min(turns, .999f));
    }

    /// <summary>
    /// One light: position and kind, direction and range, radiance and inner cone cosine, then cone: x outer cosine, y
    /// point-shadow slot + 1 (0 when the light has no cube shadow), z spot-shadow slot + 1, w spot-shadow texel width per
    /// metre from the light.
    /// </summary>
    internal static void WriteLight(Span<float> d, int kind, Vector3 position, Vector3 direction, float range, Vector3 radiance, float innerCos, float outerCos,
        int pointShadow = 0, int spotShadow = 0, float spotTexel = 0)
    {
        Set(d, 0, new Vector4(position, kind));
        Set(d, 4, new Vector4(direction, range));
        Set(d, 8, new Vector4(radiance, innerCos));
        Set(d, 12, new Vector4(outerCos, pointShadow, spotShadow, spotTexel));
    }
}
