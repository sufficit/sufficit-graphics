using System.Numerics;

namespace Sufficit.Graphics.WebGpu;

/// <summary>Lighting used when the scene has no directional light: hemispheric sky/ground plus a sun.</summary>
public sealed class SceneLighting
{
    /// <summary>Direction the sun light travels (not normalised).</summary>
    public Vector3 SunDirection { get; set; } = new(-.4f, -1, -.6f);
    /// <summary>Linear sun colour.</summary>
    public Vector3 SunColor { get; set; } = Vector3.One;
    /// <summary>Sun intensity.</summary>
    public float SunIntensity { get; set; } = 2.2f;
    /// <summary>Linear sky colour of the hemispheric light.</summary>
    public Vector3 SkyColor { get; set; } = Vector3.One;
    /// <summary>Linear ground colour of the hemispheric light.</summary>
    public Vector3 GroundColor { get; set; } = new(.25f, .24f, .22f);
    /// <summary>Hemispheric intensity.</summary>
    public float HemisphereIntensity { get; set; } = .9f;
    /// <summary>Exposure multiplier before gamma.</summary>
    public float Exposure { get; set; } = 1;
    /// <summary>Display gamma.</summary>
    public float Gamma { get; set; } = 2.2f;
}
