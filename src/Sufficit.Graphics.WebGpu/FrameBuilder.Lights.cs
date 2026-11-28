using System.Numerics;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.WebGpu;

internal sealed partial class FrameBuilder
{
    // Shadow light: the default sun when the scene has no lights, else the first directional light, else the first spot
    // light (perspective projection through its cone).
    private ShadowSetup PrepareShadow(SceneLighting lighting, List<Node> lights, BoundingBox casters)
    {
        if (lighting.Shadows && !lights.Any(l => l.Light!.Kind == LightKind.Directional) && !(lights.Count == 0 && lighting.SunIntensity > 0))
        {
            var spotIndex = lights.FindIndex(l => l.Light!.Kind == LightKind.Spot);
            if (spotIndex >= 0) return SpotShadow(lights[spotIndex], spotIndex, casters);
        }
        Vector3? direction = null;
        var index = -1;
        if (lights.Count == 0 && lighting.SunIntensity > 0) (direction, index) = (Vector3.Normalize(lighting.SunDirection), 0);
        else
            for (var i = 0; i < lights.Count; i++)
                if (lights[i].Light!.Kind == LightKind.Directional)
                {
                    (direction, index) = (Vector3.Normalize(Vector3.TransformNormal(-Vector3.UnitZ, World(lights[i]))), i);
                    break;
                }
        if (!lighting.Shadows || direction is null) return new ShadowSetup(false, index, Matrix4x4.Identity, 0);
        var matrix = ShadowMatrix(direction.Value, casters, out var radius);
        return new ShadowSetup(true, index, matrix, radius);
    }

    // Globals layout (floats): 0 viewProj, 16 cameraPos, 20 sky (w: tone mapping), 24 ground, 28 params (exposure, 1/gamma, lights, shadow light),
    // 32 shadowViewProj, 48 shadowParams (bias, normal bias, texel, enabled), 52 lights[8] x 16, 180 clear, 184 ibl, 188 sh[9], 224 inverse viewProj.
    private void WriteGlobals(Span<float> g, Matrix4x4 viewProj, Vector3 cameraPosition, SceneLighting lighting, List<Node> lights, ShadowSetup shadow, bool shadowsDrawn)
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
        foreach (var node in lights)
        {
            var light = node.Light!;
            var world = World(node);
            var direction = Vector3.Normalize(Vector3.TransformNormal(-Vector3.UnitZ, world));
            WriteLight(g.Slice(52 + count * 16, 16), (int)light.Kind, world.Translation, direction, light.Range ?? 0,
                light.Color * light.Intensity, MathF.Cos(light.InnerConeAngle), MathF.Cos(light.OuterConeAngle));
            count++;
        }
        Set(g, 28, new Vector4(lighting.Exposure, 1 / lighting.Gamma, count, shadow.LightIndex));

        var enabled = shadow.Enabled && shadowsDrawn;
        if (enabled) Write(g.Slice(32, 16), shadow.Matrix);
        var texelWorld = enabled ? 2 * shadow.Radius / lighting.ShadowMapSize : 0;
        // Perspective depth is non-linear: a tenth of the bias, the normal offset does the rest.
        var bias = shadow.Perspective ? lighting.ShadowBias * .1f : lighting.ShadowBias;
        Set(g, 48, new Vector4(bias, lighting.ShadowNormalBias * texelWorld, 1f / lighting.ShadowMapSize, enabled ? 1 : 0));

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

    private ShadowSetup SpotShadow(Node node, int index, BoundingBox casters)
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
        // Radius for the normal offset: the cone half-width a third of the way into its reach.
        return new ShadowSetup(true, index, matrix, MathF.Tan(fov / 2) * reach / 3, Perspective: true);
    }

    private static void WriteLight(Span<float> d, int kind, Vector3 position, Vector3 direction, float range, Vector3 radiance, float innerCos, float outerCos)
    {
        Set(d, 0, new Vector4(position, kind));
        Set(d, 4, new Vector4(direction, range));
        Set(d, 8, new Vector4(radiance, innerCos));
        Set(d, 12, new Vector4(outerCos, 0, 0, 0));
    }

    /// <summary>Orthographic light projection fitted around the shadow casters in the current pose.</summary>
    internal Matrix4x4 ShadowMatrix(Vector3 direction, out float radius)
    {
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
