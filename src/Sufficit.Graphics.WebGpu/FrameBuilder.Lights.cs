using System.Numerics;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.WebGpu;

internal sealed partial class FrameBuilder
{
    // Cascade shadow light: the default sun when the scene has no lights, else the first directional light. Spot lights
    // have their own budget (PrepareSpotShadows) and point lights theirs (PreparePointShadows).
    private ShadowSetup PrepareShadow(SceneLighting lighting, List<Node> lights, BoundingBox casters, OrbitCamera camera, float aspect)
    {
        if (!lighting.Shadows) return ShadowSetup.Disabled(-1);
        if (lights.Count == 0 && _localLights.Count == 0)
            return lighting.SunIntensity > 0 ? Cascades(0, Vector3.Normalize(lighting.SunDirection), camera, aspect, lighting, casters) : ShadowSetup.Disabled(-1);
        for (var i = 0; i < lights.Count; i++)
            if (lights[i].Light!.Kind == LightKind.Directional)
                return Cascades(i, Vector3.Normalize(Vector3.TransformNormal(-Vector3.UnitZ, World(lights[i]))), camera, aspect, lighting, casters);
        return ShadowSetup.Disabled(-1);
    }

    // Offsets come from GlobalsLayout, which also generates the WGSL struct.
    private void WriteGlobals(Span<float> g, Matrix4x4 viewProj, Vector3 cameraPosition, SceneLighting lighting, List<Node> lights, ShadowSetup shadow,
        bool shadowsDrawn, List<PointShadow> pointShadows, List<SpotShadow> spotShadows)
    {
        Write(g.Slice(GlobalsLayout.ViewProj, 16), viewProj);
        Set(g, GlobalsLayout.CameraPos, new Vector4(cameraPosition, 1));
        var ibl = lighting.EnvironmentSH is not null;
        // Without scene lights: the default sun and the hemisphere (unless image-based lighting replaces it).
        var unlit = lights.Count == 0 && _localLights.Count == 0;
        var hemi = unlit && !ibl ? lighting.HemisphereIntensity : 0;
        Set(g, GlobalsLayout.SkyColor, new Vector4(lighting.SkyColor * hemi, (float)lighting.ToneMapping));
        Set(g, GlobalsLayout.GroundColor, new Vector4(lighting.GroundColor * hemi, 0));

        var count = 0;
        if (unlit && lighting.SunIntensity > 0)
        {
            WriteLight(g.Slice(GlobalsLayout.Lights, GlobalsLayout.Light), 0, Vector3.Zero, Vector3.Normalize(lighting.SunDirection), 0, lighting.SunColor * lighting.SunIntensity, 0, 0);
            count = 1;
        }
        for (var i = 0; i < lights.Count; i++)
        {
            var light = lights[i].Light!;
            var world = World(lights[i]);
            var direction = Vector3.Normalize(Vector3.TransformNormal(-Vector3.UnitZ, world));
            WriteLight(g.Slice(GlobalsLayout.Lights + count * GlobalsLayout.Light, GlobalsLayout.Light), (int)light.Kind, world.Translation, direction, 0,
                light.Color * light.Intensity, 0, 0);
            count++;
        }
        Set(g, GlobalsLayout.SpotShadowParams, new Vector4(spotShadows.Count, 0, 1f / Math.Max(16, lighting.SpotShadowMapSize), 0));
        Set(g, GlobalsLayout.LocalShadowBias, new Vector4(LocalShadowDepthBias, LocalShadowSlopeBias, lighting.ShadowNormalBias, LocalShadowFilterRadius));
        for (var s = 0; s < spotShadows.Count; s++) Write(g.Slice(GlobalsLayout.SpotShadows + s * 16, 16), spotShadows[s].Matrix);
        Set(g, GlobalsLayout.PointShadowParams, new Vector4(pointShadows.Count, 0, 1f / Math.Max(16, lighting.PointShadowMapSize), PointTexelPerMetre(lighting)));
        for (var p = 0; p < pointShadows.Count; p++)
            for (var f = 0; f < 6; f++) Write(g.Slice(GlobalsLayout.PointShadows + (p * 6 + f) * 16, 16), pointShadows[p].Faces[f]);
        Set(g, GlobalsLayout.Params, new Vector4(lighting.Exposure, 1 / lighting.Gamma, count, shadow.LightIndex));
        WriteClusterGlobals(g, clustered: true);

        // The shadow matrix of the pass is cascade 0 here; each cascade's globals copy overrides it.
        var enabled = shadow.Enabled && shadowsDrawn;
        var cascades = enabled ? shadow.Matrices.Length : 0;
        if (enabled) Write(g.Slice(GlobalsLayout.ShadowViewProj, 16), shadow.Matrices[0]);
        Set(g, GlobalsLayout.ShadowParams, new Vector4(lighting.ShadowBias, cascades, 1f / lighting.ShadowMapSize, enabled ? 1 : 0));
        Set(g, GlobalsLayout.Ao, new Vector4(lighting.AmbientOcclusion, lighting.AmbientOcclusionRadius, 0, 0));
        Set(g, GlobalsLayout.Bloom, new Vector4(lighting.Bloom, lighting.BloomThreshold, .5f, lighting.BloomScatter));
        for (var i = 0; i < cascades; i++)
        {
            Write(g.Slice(GlobalsLayout.Cascades + i * 16, 16), shadow.Matrices[i]);
            Set(g, GlobalsLayout.CascadeInfo + i * 4, new Vector4(shadow.Splits[i], lighting.ShadowNormalBias * shadow.TexelWorld[i], shadow.Bands[i], 0));
        }

        Set(g, GlobalsLayout.Clear, new Vector4(lighting.Background, lighting.ShowEnvironment ? 1 : 0));
        Set(g, GlobalsLayout.Debug, new Vector4((int)lighting.DebugView,
            lighting.DebugView == DebugView.Overdraw ? 2 : SceneLighting.IsRawDebugView(lighting.DebugView) ? 1 : 0, 0, 0));
        Set(g, GlobalsLayout.Ibl, new Vector4(lighting.EnvironmentIntensity, Math.Max(0, lighting.EnvironmentMipLevels - 1), ibl ? 1 : 0, lighting.EnvironmentRotation));
        if (lighting.EnvironmentSH is { } sh)
            for (var k = 0; k < 9; k++) Set(g, GlobalsLayout.Sh + k * 4, new Vector4(sh[k], 0));
        Write(g.Slice(GlobalsLayout.InverseViewProj, 16), Matrix4x4.Invert(viewProj, out var inverseViewProj) ? inverseViewProj : Matrix4x4.Identity);

        // The clip plane is disabled in the main pass; the mirror pass overrides it.
        var weather = _source.Weather;
        Set(g, GlobalsLayout.Wind, new Vector4(weather.Wind.Direction * weather.Wind.Speed, (float)(weather.Time % 3600)));
        Set(g, GlobalsLayout.WindParams, new Vector4(weather.Wind.Gustiness, weather.Wind.GustFrequency, 0, 0));
        Set(g, GlobalsLayout.Weather, new Vector4(weather.Rain, weather.Wetness, RainDrops(weather.Rain), 9));
        Set(g, GlobalsLayout.Fog, new Vector4(weather.FogColor, weather.FogDensity));
        Set(g, GlobalsLayout.FogParams, new Vector4(weather.Anisotropy, weather.FogHeightFalloff, 0, 0));
        Set(g, GlobalsLayout.ClipPlane, Vector4.Zero);
    }

    // cone: x outer cosine, y point-shadow slot + 1 (0 when the light has no cube shadow), z spot-shadow slot + 1,
    // w spot-shadow texel width per metre from the light.
    private static void WriteLight(Span<float> d, int kind, Vector3 position, Vector3 direction, float range, Vector3 radiance, float innerCos, float outerCos,
        int pointShadow = 0, int spotShadow = 0, float spotTexel = 0)
    {
        Set(d, 0, new Vector4(position, kind));
        Set(d, 4, new Vector4(direction, range));
        Set(d, 8, new Vector4(radiance, innerCos));
        Set(d, 12, new Vector4(outerCos, pointShadow, spotShadow, spotTexel));
    }

    // Slot + 1 of light i among the point-light cube shadows (0 when it has none).
    private static int PointSlot(List<PointShadow> shadows, int light)
    {
        for (var p = 0; p < shadows.Count; p++) if (shadows[p].LightIndex == light) return p + 1;
        return 0;
    }

    /// <summary>Orthographic light projection fitted around the shadow casters in the current pose.</summary>
    internal Matrix4x4 ShadowMatrix(Vector3 direction, out float radius)
    {
        Sync();
        _synced = false;
        UpdateWorld();
        Collect(Matrix4x4.Identity, [], out var bounds);
        return ShadowMatrix(direction, bounds, out radius);
    }

    private static Matrix4x4 ShadowMatrix(Vector3 direction, BoundingBox bounds, out float radius)
    {
        radius = Math.Max(.01f, bounds.Size.Length() * .5f);
        if (bounds.IsEmpty) return Matrix4x4.Identity;
        var up = MathF.Abs(Vector3.Dot(direction, Vector3.UnitY)) > .99f ? Vector3.UnitX : Vector3.UnitY;
        var eye = bounds.Center - direction * radius * 2;
        var view = Matrix4x4.CreateLookAt(eye, bounds.Center, up);
        return view * Matrix4x4.CreateOrthographic(radius * 2, radius * 2, radius * .5f, radius * 3.5f);
    }

    // Joint positions approximate a skinned mesh's extent; padded by the bind-pose size for the flesh around bones.
    private BoundingBox SkinnedBounds(Node node)
    {
        var box = BoundingBox.Empty;
        foreach (var joint in node.Skin!.Joints) box = box.Include(World(joint).Translation);
        var pad = node.Mesh!.Primitives.Aggregate(BoundingBox.Empty, (b, p) => b.Include(LocalBounds(p))).Size.Length() * .15f;
        return box.IsEmpty ? box : new BoundingBox(box.Min - new Vector3(pad), box.Max + new Vector3(pad));
    }
}
