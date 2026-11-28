using System.Numerics;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.WebGpu;

internal sealed partial class FrameBuilder
{
    // Globals layout (floats): 0 viewProj, 16 cameraPos, 20 sky (w: tone mapping), 24 ground, 28 params (exposure, 1/gamma, lights, shadow light),
    // 32 shadowViewProj, 48 shadowParams (bias, normal bias, texel, enabled), 52 lights[8] x 16, 180 clear, 184 ibl, 188 sh[9].
    private void WriteGlobals(Span<float> g, Matrix4x4 viewProj, Vector3 cameraPosition, SceneLighting lighting, bool shadows)
    {
        Write(g[..16], viewProj);
        Set(g, 16, new Vector4(cameraPosition, 1));
        var lights = _scene.Traverse().Where(n => n.Light is not null && IsVisible(n)).Take(MaxLights).ToList();
        var ibl = lighting.EnvironmentSH is not null;
        var hemi = lights.Count == 0 && !ibl ? lighting.HemisphereIntensity : 0;
        Set(g, 20, new Vector4(lighting.SkyColor * hemi, (float)lighting.ToneMapping));
        Set(g, 24, new Vector4(lighting.GroundColor * hemi, 0));

        var count = 0;
        var shadowLight = -1;
        Vector3? shadowDirection = null;
        if (lights.Count == 0 && lighting.SunIntensity > 0)
        {
            var direction = Vector3.Normalize(lighting.SunDirection);
            WriteLight(g.Slice(52, 16), 0, Vector3.Zero, direction, 0, lighting.SunColor * lighting.SunIntensity, 0, 0);
            (count, shadowLight, shadowDirection) = (1, 0, direction);
        }
        foreach (var node in lights)
        {
            var light = node.Light!;
            var world = _world[node];
            var direction = Vector3.Normalize(Vector3.TransformNormal(-Vector3.UnitZ, world));
            WriteLight(g.Slice(52 + count * 16, 16), (int)light.Kind, world.Translation, direction, light.Range ?? 0,
                light.Color * light.Intensity, MathF.Cos(light.InnerConeAngle), MathF.Cos(light.OuterConeAngle));
            if (light.Kind == LightKind.Directional && shadowLight < 0) (shadowLight, shadowDirection) = (count, direction);
            count++;
        }
        Set(g, 28, new Vector4(lighting.Exposure, 1 / lighting.Gamma, count, shadowLight));

        var enabled = shadows && shadowDirection is not null;
        var texelWorld = 0f;
        if (enabled)
        {
            Write(g.Slice(32, 16), ShadowMatrix(shadowDirection!.Value, out var radius));
            texelWorld = 2 * radius / lighting.ShadowMapSize;
        }
        Set(g, 48, new Vector4(lighting.ShadowBias, lighting.ShadowNormalBias * texelWorld, 1f / lighting.ShadowMapSize, enabled ? 1 : 0));

        // 180 clear colour, 184 IBL parameters, 188 SH9 irradiance.
        Set(g, 180, new Vector4(lighting.Background, lighting.ShowEnvironment ? 1 : 0));
        Write(g.Slice(224, 16), Matrix4x4.Invert(viewProj, out var inverse) ? inverse : Matrix4x4.Identity);
        Set(g, 184, new Vector4(lighting.EnvironmentIntensity, Math.Max(0, lighting.EnvironmentMipLevels - 1), ibl ? 1 : 0, lighting.EnvironmentRotation));
        if (lighting.EnvironmentSH is { } sh)
            for (var k = 0; k < 9; k++) Set(g, 188 + k * 4, new Vector4(sh[k], 0));
    }

    private static void WriteLight(Span<float> d, int kind, Vector3 position, Vector3 direction, float range, Vector3 radiance, float innerCos, float outerCos)
    {
        Set(d, 0, new Vector4(position, kind));
        Set(d, 4, new Vector4(direction, range));
        Set(d, 8, new Vector4(radiance, innerCos));
        Set(d, 12, new Vector4(outerCos, 0, 0, 0));
    }

    /// <summary>Orthographic light projection fitted around the scene bounds in the current pose.</summary>
    internal Matrix4x4 ShadowMatrix(Vector3 direction, out float radius)
    {
        var bounds = BoundingBox.Empty;
        foreach (var node in _meshNodes)
            if (IsVisible(node) && node.Skin is null) bounds = bounds.Include(node.Mesh!.Bounds.Transform(_world[node]));
            else if (IsVisible(node)) bounds = bounds.Include(SkinnedBounds(node));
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
        foreach (var joint in node.Skin!.Joints) box = box.Include(_world[joint].Translation);
        var pad = node.Mesh!.Bounds.Size.Length() * .15f;
        return box.IsEmpty ? box : new BoundingBox(box.Min - new Vector3(pad), box.Max + new Vector3(pad));
    }
}
