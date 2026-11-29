using System.Numerics;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Orbit camera computed in C#: spherical position around <see cref="Target"/> (alpha around +Y from +X, beta from +Y),
/// right-handed view and a WebGPU [0, 1] depth projection.
/// </summary>
public sealed class OrbitCamera
{
    /// <summary>Point the camera looks at.</summary>
    public Vector3 Target { get; set; }
    /// <summary>Distance to the target.</summary>
    public float Radius { get; set; } = 5;
    /// <summary>Horizontal angle in radians; π/2 places the camera on +Z.</summary>
    public float Alpha { get; set; } = MathF.PI / 2;
    /// <summary>Polar angle from +Y in radians.</summary>
    public float Beta { get; set; } = 1.25f;
    /// <summary>Vertical field of view in radians.</summary>
    public float FieldOfView { get; set; } = .8f;
    /// <summary>Near plane.</summary>
    public float Near { get; set; } = .01f;
    /// <summary>Far plane.</summary>
    public float Far { get; set; } = 1000;
    /// <summary>Smallest radius allowed by zooming.</summary>
    public float MinRadius { get; set; } = .01f;
    /// <summary>Largest radius allowed by zooming.</summary>
    public float MaxRadius { get; set; } = 10000;

    /// <summary>World-space camera position.</summary>
    public Vector3 Position => Target + Radius * new Vector3(MathF.Cos(Alpha) * MathF.Sin(Beta), MathF.Cos(Beta), MathF.Sin(Alpha) * MathF.Sin(Beta));

    /// <summary>View matrix (row-vector convention).</summary>
    public Matrix4x4 View => Matrix4x4.CreateLookAt(Position, Target, Vector3.UnitY);

    /// <summary>Projection for <paramref name="aspect"/> with depth in [0, 1].</summary>
    public Matrix4x4 Projection(float aspect) => Matrix4x4.CreatePerspectiveFieldOfView(FieldOfView, Math.Max(1e-3f, aspect), Near, Far);

    /// <summary>
    /// Reverse-Z projection for <paramref name="aspect"/>: the near plane maps to depth 1 and the far plane to 0. With a
    /// floating-point depth buffer the precision stays nearly constant over distance (kilometre-scale worlds).
    /// </summary>
    public Matrix4x4 ReversedProjection(float aspect)
    {
        var p = Projection(aspect);
        // z' = w - z: same clip volume (0 <= z' <= w), depth reversed.
        p.M33 = Near / (Far - Near);
        p.M43 = Far * Near / (Far - Near);
        return p;
    }

    /// <summary>World-space ray from the eye through a point of the view.</summary>
    /// <param name="x">0 at the left edge of the view, 1 at the right edge.</param>
    /// <param name="y">0 at the top edge, 1 at the bottom edge.</param>
    /// <param name="aspect">Viewport aspect ratio.</param>
    public Ray ScreenRay(float x, float y, float aspect)
    {
        var eye = Position;
        var forward = Vector3.Normalize(Target - eye);
        var right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
        var up = Vector3.Cross(right, forward);
        var tan = MathF.Tan(FieldOfView * .5f);
        var direction = forward + right * ((2 * x - 1) * tan * Math.Max(1e-3f, aspect)) + up * ((1 - 2 * y) * tan);
        return new Ray(eye, Vector3.Normalize(direction));
    }

    /// <summary>Frames <paramref name="bounds"/> from the front, slightly above.</summary>
    public void Frame(BoundingBox bounds)
    {
        if (bounds.IsEmpty) return;
        var radius = Math.Max(.1f, bounds.Size.Length() * .5f);
        Target = bounds.Center;
        Radius = radius * 2.6f;
        MinRadius = radius * .05f;
        MaxRadius = radius * 40;
        Near = radius * .005f;
        Far = radius * 200;
        Alpha = MathF.PI / 2;
        Beta = 1.25f;
    }

    /// <summary>Rotates by a pointer drag in pixels.</summary>
    public void Rotate(float dx, float dy, float sensitivity = 1f / 200)
    {
        Alpha += dx * sensitivity;
        Beta = Math.Clamp(Beta - dy * sensitivity, .01f, MathF.PI - .01f);
    }

    /// <summary>Zooms by a wheel delta (positive moves away).</summary>
    public void Zoom(float delta) => Radius = Math.Clamp(Radius * (1 + delta * .001f), MinRadius, MaxRadius);
}
