using System.Numerics;

namespace Sufficit.Graphics.Physics;

/// <summary>Signed distances to the base of support on the ground plane (XZ). Positive is inside.</summary>
public static class SupportPolygon
{
    /// <summary>
    /// Margin to a capsule bridging two elliptical footprints with half extents <paramref name="sole"/>
    /// (X lateral, Y forward), in sole-normalised space. A single foot is a degenerate capsule.
    /// </summary>
    public static double CapsuleMargin(Vector2 point, Vector2 left, Vector2 right, Vector2 sole)
    {
        var relative = (point - left) / sole;
        var axis = (right - left) / sole;
        var lengthSquared = axis.LengthSquared();
        var projection = lengthSquared > 1e-7f ? Math.Clamp(Vector2.Dot(relative, axis) / lengthSquared, 0, 1) : 0;
        return (1 - (relative - axis * projection).Length()) * Math.Min(sole.X, sole.Y);
    }

    /// <summary>Signed distance to a convex polygon (any winding). Positive inside.</summary>
    public static double ConvexMargin(Vector2 point, ReadOnlySpan<Vector2> polygon)
    {
        if (polygon.Length == 0) return double.NegativeInfinity;
        if (polygon.Length == 1) return -Vector2.Distance(point, polygon[0]);
        var area = 0f;
        for (var i = 0; i < polygon.Length; i++)
        {
            var a = polygon[i];
            var b = polygon[(i + 1) % polygon.Length];
            area += a.X * b.Y - b.X * a.Y;
        }
        var sign = area >= 0 ? 1 : -1;
        var inside = polygon.Length >= 3;
        var nearest = double.PositiveInfinity;
        for (var i = 0; i < polygon.Length; i++)
        {
            var a = polygon[i];
            var b = polygon[(i + 1) % polygon.Length];
            var edge = b - a;
            var t = Math.Clamp(Vector2.Dot(point - a, edge) / Math.Max(1e-12f, edge.LengthSquared()), 0, 1);
            nearest = Math.Min(nearest, Vector2.Distance(point, a + edge * t));
            var cross = edge.X * (point.Y - a.Y) - edge.Y * (point.X - a.X);
            if (cross * sign < 0) inside = false;
        }
        return inside ? nearest : -nearest;
    }
}
