using System.Numerics;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.WebGpu;

internal sealed partial class FrameBuilder
{
    internal const int MaxCascades = 4;

    /// <summary>
    /// Cascaded shadow maps for a directional light: the camera frustum up to <see cref="SceneLighting.ShadowDistance"/>
    /// is split (practical split scheme, λ = 0.6); each slice gets an orthographic projection around its bounding sphere,
    /// snapped to whole texels so the shadow does not shimmer while the camera moves. Each split carries a blend band
    /// (<see cref="SceneLighting.ShadowCascadeBlend"/>) so cascades cross-fade instead of switching on a visible line.
    /// </summary>
    private ShadowSetup Cascades(int index, Vector3 direction, OrbitCamera camera, float aspect, SceneLighting lighting, BoundingBox casters)
    {
        var count = Math.Clamp(lighting.ShadowCascades, 1, MaxCascades);
        var near = Math.Max(camera.Near, .01f);
        var far = Math.Min(camera.Far, lighting.ShadowDistance);
        if (far <= near) far = near * 2;
        Matrix4x4.Invert(camera.View, out var cameraWorld);
        var eye = camera.Position;
        var forward = Vector3.Normalize(-new Vector3(cameraWorld.M31, cameraWorld.M32, cameraWorld.M33));
        var right = Vector3.Normalize(new Vector3(cameraWorld.M11, cameraWorld.M12, cameraWorld.M13));
        var up = Vector3.Normalize(new Vector3(cameraWorld.M21, cameraWorld.M22, cameraWorld.M23));
        var tanY = MathF.Tan(camera.FieldOfView / 2);
        var tanX = tanY * aspect;
        // Casters between the light and a slice must still render: pull every cascade's near plane back past them.
        var reach = casters.IsEmpty ? 50 : Vector3.Distance(eye, casters.Center) + casters.Size.Length() * .5f;
        var lightUp = MathF.Abs(Vector3.Dot(direction, Vector3.UnitY)) > .99f ? Vector3.UnitX : Vector3.UnitY;

        var matrices = new Matrix4x4[count];
        var splits = new float[count];
        var texels = new float[count];
        var bands = new float[count];
        var blend = Math.Clamp(lighting.ShadowCascadeBlend, 0, 1);
        var start = near;
        Span<Vector3> corners = stackalloc Vector3[8];
        for (var i = 0; i < count; i++)
        {
            var t = (i + 1f) / count;
            var end = .6f * near * MathF.Pow(far / near, t) + .4f * (near + (far - near) * t);
            // Bounding sphere of the slice's eight corners (rounded up so its size is stable).
            var center = Vector3.Zero;
            for (var c = 0; c < 8; c++)
            {
                var d = (c & 4) == 0 ? start : end;
                corners[c] = eye + forward * d + right * (((c & 1) == 0 ? -1 : 1) * tanX * d) + up * (((c & 2) == 0 ? -1 : 1) * tanY * d);
                center += corners[c];
            }
            center /= 8;
            var radius = 0f;
            foreach (var corner in corners) radius = Math.Max(radius, Vector3.Distance(center, corner));
            radius = MathF.Ceiling(radius * 16) / 16;
            var texel = 2 * radius / lighting.ShadowMapSize;
            // Snap the centre to the texel grid in light space.
            var lightView = Matrix4x4.CreateLookAt(Vector3.Zero, direction, lightUp);
            var local = Vector3.Transform(center, lightView);
            local = new Vector3(MathF.Floor(local.X / texel) * texel, MathF.Floor(local.Y / texel) * texel, local.Z);
            Matrix4x4.Invert(lightView, out var lightWorld);
            center = Vector3.Transform(local, lightWorld);
            var back = radius + reach;
            var view = Matrix4x4.CreateLookAt(center - direction * back, center, lightUp);
            matrices[i] = view * Matrix4x4.CreateOrthographic(radius * 2, radius * 2, .01f, back + radius);
            splits[i] = end;
            // Transition band before the split, where the shader mixes this cascade with the next (or fades out).
            bands[i] = blend * (end - start);
            texels[i] = texel;
            start = end;
        }
        return new ShadowSetup(true, index, matrices, splits, texels, bands);
    }
}
