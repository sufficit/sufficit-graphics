using System.Numerics;

namespace Sufficit.Graphics.Geometry;

/// <summary>
/// Half-line from <see cref="Origin"/> along <see cref="Direction"/>. Distances are measured in units of the direction
/// length, so they are metres when the direction is a unit vector.
/// </summary>
public readonly record struct Ray(Vector3 Origin, Vector3 Direction)
{
    /// <summary>Point at <paramref name="distance"/> along the ray.</summary>
    public Vector3 At(float distance) => Origin + Direction * distance;

    /// <summary>
    /// The same ray in the space reached through <paramref name="matrix"/>. The direction is not renormalised, so a
    /// distance found in the new space is also valid in the original one.
    /// </summary>
    public Ray Transform(Matrix4x4 matrix) => new(Vector3.Transform(Origin, matrix), Vector3.TransformNormal(Direction, matrix));

    /// <summary>Slab test against a box. <paramref name="distance"/> is the entry distance (0 when the origin is inside).</summary>
    public bool Intersects(BoundingBox box, out float distance)
    {
        distance = 0;
        if (box.IsEmpty) return false;
        float near = 0, far = float.PositiveInfinity;
        return Slab(Origin.X, Direction.X, box.Min.X, box.Max.X, ref near, ref far)
            && Slab(Origin.Y, Direction.Y, box.Min.Y, box.Max.Y, ref near, ref far)
            && Slab(Origin.Z, Direction.Z, box.Min.Z, box.Max.Z, ref near, ref far)
            && (distance = near) >= 0;
    }

    private static bool Slab(float origin, float direction, float min, float max, ref float near, ref float far)
    {
        // Parallel to the slab: inside or outside for the whole ray.
        if (MathF.Abs(direction) < 1e-20f) return origin >= min && origin <= max;
        var (a, b) = ((min - origin) / direction, (max - origin) / direction);
        if (a > b) (a, b) = (b, a);
        near = MathF.Max(near, a);
        far = MathF.Min(far, b);
        return near <= far;
    }

    /// <summary>
    /// Möller–Trumbore test against the triangle <paramref name="a"/>, <paramref name="b"/>, <paramref name="c"/>.
    /// </summary>
    /// <param name="a">First vertex.</param>
    /// <param name="b">Second vertex.</param>
    /// <param name="c">Third vertex.</param>
    /// <param name="distance">Distance to the hit.</param>
    /// <param name="front">True when the ray meets the counter-clockwise (front) side.</param>
    public bool Intersects(Vector3 a, Vector3 b, Vector3 c, out float distance, out bool front)
    {
        (distance, front) = (0, false);
        var (edge1, edge2) = (b - a, c - a);
        var p = Vector3.Cross(Direction, edge2);
        var det = Vector3.Dot(edge1, p);
        // Relative epsilon: the test must not depend on the size of the triangle or of the direction.
        if (MathF.Abs(det) <= 1e-12f * edge1.Length() * edge2.Length() * Direction.Length()) return false;
        var inv = 1 / det;
        var t = Origin - a;
        var u = Vector3.Dot(t, p) * inv;
        if (u < 0 || u > 1) return false;
        var q = Vector3.Cross(t, edge1);
        var v = Vector3.Dot(Direction, q) * inv;
        if (v < 0 || u + v > 1) return false;
        distance = Vector3.Dot(edge2, q) * inv;
        front = det > 0;
        return distance >= 0;
    }
}
