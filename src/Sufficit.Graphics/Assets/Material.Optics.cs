namespace Sufficit.Graphics.Assets;

public sealed partial class Material
{
    /// <summary>Thin-film iridescence strength, 0..1 (KHR_materials_iridescence).</summary>
    public float IridescenceFactor { get; set; }
    /// <summary>Iridescence strength in R, multiplied by <see cref="IridescenceFactor"/>.</summary>
    public TextureReference? IridescenceTexture { get; set; }
    /// <summary>Index of refraction of the thin film.</summary>
    public float IridescenceIor { get; set; } = 1.3f;
    /// <summary>Film thickness in nanometres where <see cref="IridescenceThicknessTexture"/> reads 0.</summary>
    public float IridescenceThicknessMinimum { get; set; } = 100;
    /// <summary>Film thickness in nanometres where the thickness texture reads 1, and without a texture.</summary>
    public float IridescenceThicknessMaximum { get; set; } = 400;
    /// <summary>Film thickness in G, between the minimum and the maximum.</summary>
    public TextureReference? IridescenceThicknessTexture { get; set; }

    /// <summary>Anisotropy strength, 0..1 (KHR_materials_anisotropy): stretches highlights along the direction.</summary>
    public float AnisotropyStrength { get; set; }
    /// <summary>Counter-clockwise rotation of the anisotropy direction in tangent space, in radians.</summary>
    public float AnisotropyRotation { get; set; }
    /// <summary>Direction in RG (tangent space, [-1, 1] encoded) and strength in B.</summary>
    public TextureReference? AnisotropyTexture { get; set; }

    /// <summary>Spread of the index of refraction across wavelengths (KHR_materials_dispersion): 20 / Abbe number.</summary>
    public float Dispersion { get; set; }
}
