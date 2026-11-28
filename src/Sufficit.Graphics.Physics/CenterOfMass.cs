using System.Numerics;

namespace Sufficit.Graphics.Physics;

/// <summary>Accumulates weighted points or segments into a centre of mass.</summary>
public struct CenterOfMass
{
    private Vector3 _sum;
    private double _mass;

    /// <summary>Accumulated mass (or fraction).</summary>
    public readonly double Mass => _mass;

    /// <summary>Weighted average position; zero when empty.</summary>
    public readonly Vector3 Value => _mass > 0 ? _sum / (float)_mass : Vector3.Zero;

    /// <summary>Adds a point mass.</summary>
    public void Add(Vector3 position, double mass)
    {
        _sum += position * (float)mass;
        _mass += mass;
    }

    /// <summary>Adds a segment from <paramref name="proximal"/> to <paramref name="distal"/>.</summary>
    public void Add(Vector3 proximal, Vector3 distal, SegmentMass segment, double totalMass = 1) =>
        Add(Vector3.Lerp(proximal, distal, (float)segment.CenterRatio), segment.Fraction * totalMass);
}
