using System.Numerics;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.WebGpu;

internal sealed partial class FrameBuilder
{
    // Shadow light: the default sun when the scene has no lights, else the first directional light (cascades), else the
    // first spot light (one perspective projection through its cone).
    private ShadowSetup PrepareShadow(SceneLighting lighting, List<Node> lights, BoundingBox casters, OrbitCamera camera, float aspect)
    {
        if (!lighting.Shadows) return ShadowSetup.Disabled(-1);
        if (lights.Count == 0)
            return lighting.SunIntensity > 0 ? Cascades(0, Vector3.Normalize(lighting.SunDirection), camera, aspect, lighting, casters) : ShadowSetup.Disabled(-1);
        for (var i = 0; i < lights.Count; i++)
            if (lights[i].Light!.Kind == LightKind.Directional)
                return Cascades(i, Vector3.Normalize(Vector3.TransformNormal(-Vector3.UnitZ, World(lights[i]))), camera, aspect, lighting, casters);
        var spotIndex = lights.FindIndex(l => l.Light!.Kind == LightKind.Spot);
        return spotIndex >= 0 ? SpotShadow(lights[spotIndex], spotIndex, casters, lighting) : ShadowSetup.Disabled(-1);
    }

    private ShadowSetup SpotShadow(Node node, int index, BoundingBox casters, SceneLighting lighting)
    {
        var world = World(node);
        var position = world.Translation;
        var direction = Vector3.Normalize(Vector3.TransformNormal(-Vector3.UnitZ, world));
        var light = node.Light!;
        var reach = light.Range ?? (casters.IsEmpty ? 50 : Vector3.Distance(position, casters.Center) + casters.Size.Length() * .5f);
        var up = MathF.Abs(Vector3.Dot(direction, Vector3.UnitY)) > .99f ? Vector3.UnitX : Vector3.UnitY;
        var view = Matrix4x4.CreateLookAt(position, position + direction, up);
        var fov = Math.Clamp(light.OuterConeAngle * 2 + .1f, .1f, 3f);
        var matrix = view * Matrix4x4.CreatePerspectiveFieldOfView(fov, 1, Math.Max(.05f, reach * .002f), Math.Max(1, reach));
        // Texel for the normal offset: the cone width a third of the way into its reach.
        var texel = 2 * MathF.Tan(fov / 2) * reach / 3 / lighting.ShadowMapSize;
        return new ShadowSetup(true, index, [matrix], [float.MaxValue], [texel], [0], Perspective: true);
    }

    // Globals layout (floats): 0 viewProj, 16 cameraPos, 20 sky (w: tone mapping), 24 ground, 28 params (exposure, 1/gamma, lights, shadow light),
    // 32 shadowViewProj, 48 shadowParams (bias, normal bias, texel, enabled), 52 lights[8] x 16, 180 clear, 184 ibl, 188 sh[9], 224 inverse viewProj.
    // 352 point-shadow params (count, bias, texel, normal offset per metre), 356 point-shadow face matrices (6 per light).
    private void WriteGlobals(Span<float> g, Matrix4x4 viewProj, Vector3 cameraPosition, SceneLighting lighting, List<Node> lights, ShadowSetup shadow,
        bool shadowsDrawn, List<PointShadow> pointShadows)
    {
        Write(g[..16], viewProj);
        Set(g, 16, new Vector4(cameraPosition, 1));
        var ibl = lighting.EnvironmentSH is not null;
        var hemi = lights.Count == 0 && !ibl ? lighting.HemisphereIntensity : 0;
        Set(g, 20, new Vector4(lighting.SkyColor * hemi, (float)lighting.ToneMapping));
        Set(g, 24, new Vector4(lighting.GroundColor * hemi, 0));

        var count = 0;
        if (lights.Count == 0 && lighting.SunIntensity > 0)
        {
            WriteLight(g.Slice(52, 16), 0, Vector3.Zero, Vector3.Normalize(lighting.SunDirection), 0, lighting.SunColor * lighting.SunIntensity, 0, 0);
            count = 1;
        }
        for (var i = 0; i < lights.Count; i++)
        {
            var light = lights[i].Light!;
            var world = World(lights[i]);
            var direction = Vector3.Normalize(Vector3.TransformNormal(-Vector3.UnitZ, world));
            WriteLight(g.Slice(52 + count * 16, 16), (int)light.Kind, world.Translation, direction, light.Range ?? 0,
                light.Color * light.Intensity, MathF.Cos(light.InnerConeAngle), MathF.Cos(light.OuterConeAngle),
                pointShadows.FindIndex(p => p.LightIndex == i) + 1);
            count++;
        }
        Set(g, 352, new Vector4(pointShadows.Count, lighting.ShadowBias * .1f, 1f / Math.Max(16, lighting.PointShadowMapSize), PointNormalOffset(lighting)));
        for (var p = 0; p < pointShadows.Count; p++)
            for (var f = 0; f < 6; f++) Write(g.Slice(356 + (p * 6 + f) * 16, 16), pointShadows[p].Faces[f]);
        Set(g, 28, new Vector4(lighting.Exposure, 1 / lighting.Gamma, count, shadow.LightIndex));

        // 32 shadow matrix of the pass (cascade 0 here; each cascade's globals copy overrides it), 48 shadow params
        // (bias, cascade count, texel, enabled), 264 cascade matrices, 328 cascade info (far split, normal offset, blend band).
        var enabled = shadow.Enabled && shadowsDrawn;
        var cascades = enabled ? shadow.Matrices.Length : 0;
        if (enabled) Write(g.Slice(32, 16), shadow.Matrices[0]);
        // Perspective depth is non-linear: a tenth of the bias, the normal offset does the rest.
        var bias = shadow.Perspective ? lighting.ShadowBias * .1f : lighting.ShadowBias;
        Set(g, 48, new Vector4(bias, cascades, 1f / lighting.ShadowMapSize, enabled ? 1 : 0));
        // 344 ambient occlusion (strength, radius).
        Set(g, 344, new Vector4(lighting.AmbientOcclusion, lighting.AmbientOcclusionRadius, 0, 0));
        // 348 bloom (intensity, threshold, knee).
        Set(g, 348, new Vector4(lighting.Bloom, lighting.BloomThreshold, .5f, lighting.BloomScatter));
        for (var i = 0; i < cascades; i++)
        {
            Write(g.Slice(264 + i * 16, 16), shadow.Matrices[i]);
            Set(g, 328 + i * 4, new Vector4(shadow.Splits[i], lighting.ShadowNormalBias * shadow.TexelWorld[i], shadow.Bands[i], 0));
        }

        Set(g, 180, new Vector4(lighting.Background, lighting.ShowEnvironment ? 1 : 0));
        Set(g, 184, new Vector4(lighting.EnvironmentIntensity, Math.Max(0, lighting.EnvironmentMipLevels - 1), ibl ? 1 : 0, lighting.EnvironmentRotation));
        if (lighting.EnvironmentSH is { } sh)
            for (var k = 0; k < 9; k++) Set(g, 188 + k * 4, new Vector4(sh[k], 0));
        Write(g.Slice(224, 16), Matrix4x4.Invert(viewProj, out var inverseViewProj) ? inverseViewProj : Matrix4x4.Identity);

        // 240 wind, 244 wind params, 248 weather, 252 fog, 256 fog params, 260 clip plane (main pass: disabled).
        var weather = _source.Weather;
        Set(g, 240, new Vector4(weather.Wind.Direction * weather.Wind.Speed, (float)(weather.Time % 3600)));
        Set(g, 244, new Vector4(weather.Wind.Gustiness, weather.Wind.GustFrequency, 0, 0));
        Set(g, 248, new Vector4(weather.Rain, weather.Wetness, RainDrops(weather.Rain), 9));
        Set(g, 252, new Vector4(weather.FogColor, weather.FogDensity));
        Set(g, 256, new Vector4(weather.Anisotropy, weather.FogHeightFalloff, 0, 0));
        Set(g, 260, Vector4.Zero);
    }

    // cone: x outer cosine, y point-shadow slot + 1 (0 when the light has no cube shadow).
    private static void WriteLight(Span<float> d, int kind, Vector3 position, Vector3 direction, float range, Vector3 radiance, float innerCos, float outerCos,
        int pointShadow = 0)
    {
        Set(d, 0, new Vector4(position, kind));
        Set(d, 4, new Vector4(direction, range));
        Set(d, 8, new Vector4(radiance, innerCos));
        Set(d, 12, new Vector4(outerCos, pointShadow, 0, 0));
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
