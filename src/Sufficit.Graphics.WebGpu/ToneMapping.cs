namespace Sufficit.Graphics.WebGpu;

/// <summary>Display transform applied before gamma.</summary>
public enum ToneMapping
{
    /// <summary>Clamp only (matches Babylon.js defaults).</summary>
    None = 0,
    /// <summary>Khronos PBR Neutral: keeps base colours, compresses highlights (recommended for glTF).</summary>
    KhronosPbrNeutral = 1
}
