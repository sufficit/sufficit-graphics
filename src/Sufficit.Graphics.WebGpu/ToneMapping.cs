namespace Sufficit.Graphics.WebGpu;

/// <summary>Display transform applied before gamma.</summary>
public enum ToneMapping
{
    /// <summary>Clamp only (closest to Babylon.js defaults).</summary>
    None = 0,
    /// <summary>Khronos PBR Neutral: keeps base colours, compresses highlights (recommended for glTF).</summary>
    KhronosPbrNeutral = 1,
    /// <summary>AgX (Troy Sobotka), polynomial fit: filmic, desaturates very bright highlights.</summary>
    AgX = 2,
    /// <summary>ACES RRT+ODT, Stephen Hill fit: contrasty filmic look.</summary>
    Aces = 3,
    /// <summary>
    /// The Khronos glTF Render Fidelity reference encode: <see cref="Aces"/>, then a pure 2.2 power (not the sRGB curve),
    /// clipped at 0.9999 and truncated to 8 bits, as the harness's Blender Cycles script does. Used by
    /// <see cref="SceneLighting.UseFidelityPreset"/>; for other uses prefer <see cref="Aces"/>.
    /// </summary>
    AcesGamma22 = 4
}
