namespace Sufficit.Graphics.Physics;

/// <summary>Segment mass fractions for a humanoid body.</summary>
public sealed class SegmentMassTable
{
    private readonly SegmentMass[] _segments;

    /// <summary>Creates a table; limb fractions are per side and the whole body must sum to one.</summary>
    public SegmentMassTable(IReadOnlyDictionary<BodySegment, SegmentMass> segments)
    {
        _segments = new SegmentMass[Enum.GetValues<BodySegment>().Length];
        foreach (var (segment, mass) in segments) _segments[(int)segment] = mass;
        var total = Enum.GetValues<BodySegment>().Sum(s => this[s].Fraction * (IsLimb(s) ? 2 : 1));
        if (Math.Abs(total - 1) > .005) throw new ArgumentException($"Segment fractions sum to {total:0.###}; expected 1.", nameof(segments));
    }

    /// <summary>
    /// Rounded fractions informed by de Leva (1996), "Adjustments to Zatsiorsky-Seluyanov's segment inertia
    /// parameters", J. Biomech. 29(9), Table 4. Tuned for real-time characters (sexes averaged).
    /// </summary>
    public static SegmentMassTable DeLeva { get; } = new(new Dictionary<BodySegment, SegmentMass>
    {
        [BodySegment.Head] = new(.07, .50),
        [BodySegment.Thorax] = new(.16, .53),
        [BodySegment.Abdomen] = new(.16, .48),
        [BodySegment.Pelvis] = new(.11, .50),
        [BodySegment.UpperArm] = new(.027, .58),
        [BodySegment.Forearm] = new(.016, .46),
        [BodySegment.Hand] = new(.007, .50),
        [BodySegment.Thigh] = new(.142, .41),
        [BodySegment.Shank] = new(.044, .44),
        [BodySegment.Foot] = new(.014, .45)
    });

    /// <summary>Mass data of one segment.</summary>
    public SegmentMass this[BodySegment segment] => _segments[(int)segment];

    /// <summary>Mass in kilograms of one segment for a body of <paramref name="totalMass"/> kg.</summary>
    public double Mass(BodySegment segment, double totalMass) => this[segment].Fraction * totalMass;

    /// <summary>True for segments that exist on both sides.</summary>
    public static bool IsLimb(BodySegment segment) => segment >= BodySegment.UpperArm;
}
