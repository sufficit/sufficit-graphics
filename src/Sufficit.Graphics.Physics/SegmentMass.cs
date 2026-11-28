namespace Sufficit.Graphics.Physics;

/// <summary>Mass fraction of total body mass and centre-of-mass position along a segment (0 proximal, 1 distal).</summary>
public readonly record struct SegmentMass(double Fraction, double CenterRatio);
