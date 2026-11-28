using System.Numerics;

namespace Sufficit.Graphics.WebGpu;

/// <summary>Default lighting (hemispheric sky/ground plus a sun, used when the scene has no lights) and shadow settings.</summary>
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
    /// <summary>Highlight compression; glTF light units (candela, lux) need it for bright scenes.</summary>
    public ToneMapping ToneMapping { get; set; } = ToneMapping.KhronosPbrNeutral;
    /// <summary>Display gamma.</summary>
    public float Gamma { get; set; } = 2.2f;
    /// <summary>Cast shadows from the first directional light (or the default sun).</summary>
    public bool Shadows { get; set; } = true;
    /// <summary>Shadow map resolution in texels.</summary>
    public int ShadowMapSize { get; set; } = 2048;
    /// <summary>Constant depth bias in light clip space.</summary>
    public float ShadowBias { get; set; } = .002f;
    /// <summary>Offset along the normal in world units, scaled by the texel size.</summary>
    public float ShadowNormalBias { get; set; } = 1.5f;
}
