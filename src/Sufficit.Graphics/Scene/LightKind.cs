using System.Numerics;

namespace Sufficit.Graphics;

/// <summary>Punctual light kind (KHR_lights_punctual).</summary>
public enum LightKind
{
    /// <summary>Directional, shining down local -Z. Intensity in lux.</summary>
    Directional,
    /// <summary>Point. Intensity in candela.</summary>
    Point,
    /// <summary>Spot, shining down local -Z. Intensity in candela.</summary>
    Spot
}
