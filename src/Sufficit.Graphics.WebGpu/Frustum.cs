using System.Numerics;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.WebGpu;

/// <summary>Six clip planes extracted from a row-vector view-projection with depth in [0, 1].</summary>
internal readonly struct Frustum
{
    private readonly Vector4 _left, _right, _bottom, _top, _near, _far;

    private Frustum(Vector4 left, Vector4 right, Vector4 bottom, Vector4 top, Vector4 near, Vector4 far) =>
        (_left, _right, _bottom, _top, _near, _far) = (left, right, bottom, top, near, far);

    /// <summary>Planes of <paramref name="m"/>, where clip = v · M (columns hold the clip components).</summary>
    internal static Frustum FromMatrix(Matrix4x4 m)
    {
        var x = new Vector4(m.M11, m.M21, m.M31, m.M41);
        var y = new Vector4(m.M12, m.M22, m.M32, m.M42);
        var z = new Vector4(m.M13, m.M23, m.M33, m.M43);
        var w = new Vector4(m.M14, m.M24, m.M34, m.M44);
        return new Frustum(w + x, w - x, w + y, w - y, z, w - z);
    }

    /// <summary>False only when the box is entirely outside one plane (conservative).</summary>
    internal bool Intersects(BoundingBox box)
    {
        if (box.IsEmpty) return false;
        return Inside(_left, box) && Inside(_right, box) && Inside(_bottom, box) && Inside(_top, box) && Inside(_near, box) && Inside(_far, box);
    }

    private static bool Inside(Vector4 plane, BoundingBox box)
    {
        var p = new Vector3(plane.X >= 0 ? box.Max.X : box.Min.X, plane.Y >= 0 ? box.Max.Y : box.Min.Y, plane.Z >= 0 ? box.Max.Z : box.Min.Z);
        return plane.X * p.X + plane.Y * p.Y + plane.Z * p.Z + plane.W >= 0;
    }
}
