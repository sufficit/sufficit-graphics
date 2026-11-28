using System.Numerics;

namespace Sufficit.Graphics.Geometry;

/// <summary>Axis-aligned bounding box. An empty box has <see cref="Min"/> greater than <see cref="Max"/>.</summary>
public readonly record struct BoundingBox(Vector3 Min, Vector3 Max)
{
    /// <summary>A box that contains nothing; including any point makes it valid.</summary>
    public static BoundingBox Empty { get; } = new(new Vector3(float.PositiveInfinity), new Vector3(float.NegativeInfinity));

    /// <summary>True when the box contains at least one point.</summary>
    public bool IsEmpty => Min.X > Max.X || Min.Y > Max.Y || Min.Z > Max.Z;

    /// <summary>Centre of the box.</summary>
    public Vector3 Center => (Min + Max) * .5f;

    /// <summary>Edge lengths of the box.</summary>
    public Vector3 Size => IsEmpty ? Vector3.Zero : Max - Min;

    /// <summary>Returns a box that also contains <paramref name="point"/>.</summary>
    public BoundingBox Include(Vector3 point) => new(Vector3.Min(Min, point), Vector3.Max(Max, point));

    /// <summary>Returns a box that also contains <paramref name="other"/>.</summary>
    public BoundingBox Include(BoundingBox other) =>
        other.IsEmpty ? this : IsEmpty ? other : new(Vector3.Min(Min, other.Min), Vector3.Max(Max, other.Max));

    /// <summary>Builds the box of a set of points.</summary>
    public static BoundingBox FromPoints(ReadOnlySpan<Vector3> points)
    {
        var box = Empty;
        foreach (var point in points) box = box.Include(point);
        return box;
    }

    /// <summary>
    /// Tight box of this box after the affine <paramref name="matrix"/> (Arvo's method: transformed centre plus the
    /// extents through the absolute 3x3, equivalent to transforming the eight corners).
    /// </summary>
    public BoundingBox Transform(in Matrix4x4 matrix)
    {
        if (IsEmpty) return this;
        var center = (Min + Max) * .5f;
        var extent = (Max - Min) * .5f;
        var c = Vector3.Transform(center, matrix);
        var e = new Vector3(
            MathF.Abs(matrix.M11) * extent.X + MathF.Abs(matrix.M21) * extent.Y + MathF.Abs(matrix.M31) * extent.Z,
            MathF.Abs(matrix.M12) * extent.X + MathF.Abs(matrix.M22) * extent.Y + MathF.Abs(matrix.M32) * extent.Z,
            MathF.Abs(matrix.M13) * extent.X + MathF.Abs(matrix.M23) * extent.Y + MathF.Abs(matrix.M33) * extent.Z);
        return new BoundingBox(c - e, c + e);
    }
}
