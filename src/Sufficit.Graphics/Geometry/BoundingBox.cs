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

    /// <summary>Box that contains this box after <paramref name="matrix"/> is applied to its eight corners.</summary>
    public BoundingBox Transform(Matrix4x4 matrix)
    {
        if (IsEmpty) return this;
        var result = Empty;
        for (var i = 0; i < 8; i++)
        {
            var corner = new Vector3((i & 1) == 0 ? Min.X : Max.X, (i & 2) == 0 ? Min.Y : Max.Y, (i & 4) == 0 ? Min.Z : Max.Z);
            result = result.Include(Vector3.Transform(corner, matrix));
        }
        return result;
    }
}
