using System.Numerics;

namespace Sufficit.Graphics;

/// <summary>Punctual light attached to a node.</summary>
public sealed class Light
{
    /// <summary>Optional name.</summary>
    public string? Name { get; set; }
    /// <summary>Kind.</summary>
    public LightKind Kind { get; set; }
    /// <summary>Linear RGB colour.</summary>
    public Vector3 Color { get; set; } = Vector3.One;
    /// <summary>Intensity (lux for directional, candela otherwise).</summary>
    public float Intensity { get; set; } = 1;
    /// <summary>Range cutoff; null is infinite.</summary>
    public float? Range { get; set; }
    /// <summary>Spot inner cone angle in radians.</summary>
    public float InnerConeAngle { get; set; }
    /// <summary>Spot outer cone angle in radians.</summary>
    public float OuterConeAngle { get; set; } = MathF.PI / 4;
}
