using System.Numerics;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// The cascade shadow of the frame: the light (the default sun when the scene has no lights, else the first directional
/// light) and its cascades. The arrays of the result are reused while the cascade count stays the same.
/// </summary>
internal sealed class CascadeShadows(FrameScene scene)
{
    /// <summary>Most cascades.</summary>
    internal const int MaxCascades = 4;

    /// <summary>The longest interval, in frames, between redraws of a far cascade (<see cref="IntervalOf"/>).</summary>
    internal const int MaxInterval = 8;

    /// <summary>How much larger a cascade redrawn less often than every frame is fitted, so it still covers its slice while the camera moves.</summary>
    internal const float Margin = .125f;

    /// <summary>Frames between redraws of cascade 1 while its casters change (<see cref="RenderQuality.ShadowCascadeInterval"/>; 1: every frame).</summary>
    internal int UpdateInterval { get; set; } = 1;

    /// <summary>The angle in degrees the light may turn before the cascades follow (<see cref="RenderQuality.ShadowLightStep"/>; 0: at once).</summary>
    internal float LightStep { get; set; }

    /// <summary>
    /// Frames between redraws of <paramref name="cascade"/> for an interval of <paramref name="interval"/>: the first cascade
    /// every frame, then the interval doubling per cascade, at most <see cref="MaxInterval"/>.
    /// </summary>
    internal static int IntervalOf(int cascade, int interval) =>
        cascade <= 0 || interval <= 1 ? 1 : Math.Min(Math.Min(interval, MaxInterval) << (cascade - 1), MaxInterval);

    // The direction the cascades were last fitted to and the light it belongs to (LightStep).
    private Vector3 _held;
    private int _heldLight = int.MinValue;

    /// <summary>
    /// The direction the cascades are fitted to: the light's own, or the one held since it last turned more than
    /// <see cref="LightStep"/> away from it. Another light, or no step, follows at once.
    /// </summary>
    private Vector3 Hold(int light, Vector3 direction)
    {
        // The sine of the angle: a dot product cannot resolve hundredths of a degree in single precision.
        if (LightStep <= 0 || light != _heldLight || !(Vector3.Cross(_held, direction).Length() <= MathF.Sin(LightStep * MathF.PI / 180))
            || Vector3.Dot(_held, direction) <= 0)
            (_held, _heldLight) = (direction, light);
        return _held;
    }

    /// <summary>The most cascades the renderer's quality allows (<see cref="RenderQuality.MaxShadowCascades"/>).</summary>
    internal int MaxCount { get; set; } = MaxCascades;

    private Matrix4x4[] _matrices = [];
    private float[] _splits = [], _texels = [], _bands = [], _radii = [];
    private Vector3[] _centers = [];

    /// <summary>
    /// Cascade shadow light: the default sun (or the sky's) when the scene has no lights (<paramref name="localLights"/> is 0, or any
    /// count with a sky), else the first
    /// directional light. Spot lights have their own budget (<see cref="SpotShadowPlanner"/>) and point lights theirs
    /// (<see cref="PointShadowPlanner"/>).
    /// </summary>
    internal ShadowSetup Prepare(SceneLighting lighting, List<Node> lights, int localLights, BoundingBox casters, OrbitCamera camera, float aspect)
    {
        if (!lighting.Shadows) return ShadowSetup.Disabled(-1);
        if (lighting.UsesDefaultSun(lights.Count, localLights))
            return lighting.HasDefaultSun ? Cascades(0, lighting.DefaultSunDirection, camera, aspect, lighting, casters) : ShadowSetup.Disabled(-1);
        for (var i = 0; i < lights.Count; i++)
            if (lights[i].Light!.Kind == LightKind.Directional)
                return Cascades(i, Vector3.Normalize(Vector3.TransformNormal(-Vector3.UnitZ, scene.World(lights[i]))), camera, aspect, lighting, casters);
        return ShadowSetup.Disabled(-1);
    }

    /// <summary>
    /// Cascaded shadow maps for a directional light: the camera frustum up to <see cref="SceneLighting.ShadowDistance"/>
    /// is split (practical split scheme, λ = 0.6); each slice gets an orthographic projection around its bounding sphere,
    /// snapped to whole texels so the shadow does not shimmer while the camera moves. Each split carries a blend band
    /// (<see cref="SceneLighting.ShadowCascadeBlend"/>) so cascades cross-fade instead of switching on a visible line.
    /// </summary>
    private ShadowSetup Cascades(int index, Vector3 direction, OrbitCamera camera, float aspect, SceneLighting lighting, BoundingBox casters)
    {
        direction = Hold(index, direction);
        var count = Math.Clamp(lighting.ShadowCascades, 1, Math.Clamp(MaxCount, 1, MaxCascades));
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

        if (_matrices.Length != count)
        {
            (_matrices, _splits, _texels, _bands) = (new Matrix4x4[count], new float[count], new float[count], new float[count]);
            (_centers, _radii) = (new Vector3[count], new float[count]);
        }
        var (matrices, splits, texels, bands) = (_matrices, _splits, _texels, _bands);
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
            (_centers[i], _radii[i]) = (center, radius);
            // A cascade redrawn less often than every frame is fitted larger, so the projection it was drawn with still
            // covers the slice a few frames later.
            if (IntervalOf(i, UpdateInterval) > 1) radius *= 1 + Margin;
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
        return new ShadowSetup(true, index, matrices, splits, texels, bands, _centers, _radii);
    }

    /// <summary>Orthographic light projection fitted around <paramref name="bounds"/> (the shadow casters).</summary>
    internal static Matrix4x4 FitMatrix(Vector3 direction, BoundingBox bounds, out float radius)
    {
        radius = Math.Max(.01f, bounds.Size.Length() * .5f);
        if (bounds.IsEmpty) return Matrix4x4.Identity;
        var up = MathF.Abs(Vector3.Dot(direction, Vector3.UnitY)) > .99f ? Vector3.UnitX : Vector3.UnitY;
        var eye = bounds.Center - direction * radius * 2;
        var view = Matrix4x4.CreateLookAt(eye, bounds.Center, up);
        return view * Matrix4x4.CreateOrthographic(radius * 2, radius * 2, radius * .5f, radius * 3.5f);
    }
}
