namespace Sufficit.Graphics.Assets;

public sealed partial class Material
{
    /// <summary>Transmission in R, multiplied by <see cref="TransmissionFactor"/> (KHR_materials_transmission).</summary>
    public TextureReference? TransmissionTexture { get; set; }
    /// <summary>Thickness in G, multiplied by <see cref="ThicknessFactor"/> (KHR_materials_volume).</summary>
    public TextureReference? ThicknessTexture { get; set; }
    /// <summary>Specular strength in A, multiplied by <see cref="SpecularFactor"/> (KHR_materials_specular).</summary>
    public TextureReference? SpecularTexture { get; set; }
    /// <summary>Specular colour in RGB (sRGB), multiplied by <see cref="SpecularColorFactor"/> (KHR_materials_specular).</summary>
    public TextureReference? SpecularColorTexture { get; set; }
    /// <summary>Clear coat strength in R, multiplied by <see cref="ClearcoatFactor"/> (KHR_materials_clearcoat).</summary>
    public TextureReference? ClearcoatTexture { get; set; }
    /// <summary>Clear coat roughness in G, multiplied by <see cref="ClearcoatRoughnessFactor"/>.</summary>
    public TextureReference? ClearcoatRoughnessTexture { get; set; }
    /// <summary>Tangent-space normal map of the clear coat; <see cref="TextureReference.Scale"/> is the normal scale.</summary>
    public TextureReference? ClearcoatNormalTexture { get; set; }
    /// <summary>Sheen colour in RGB (sRGB), multiplied by <see cref="SheenColorFactor"/> (KHR_materials_sheen).</summary>
    public TextureReference? SheenColorTexture { get; set; }
    /// <summary>Sheen roughness in A, multiplied by <see cref="SheenRoughnessFactor"/>.</summary>
    public TextureReference? SheenRoughnessTexture { get; set; }

    /// <summary>
    /// Glossiness in A, from a KHR_materials_pbrSpecularGlossiness material converted to metallic-roughness. When set,
    /// the perceptual roughness is <c>1 - (1 - RoughnessFactor) * A</c> (the factor holds one minus the glossiness factor).
    /// </summary>
    public TextureReference? GlossinessTexture { get; set; }

    /// <summary>Every texture the material references, core maps first.</summary>
    public IEnumerable<TextureReference> TextureReferences()
    {
        TextureReference?[] all =
        [
            BaseColorTexture, MetallicRoughnessTexture, NormalTexture, OcclusionTexture, EmissiveTexture, TransmissionTexture,
            ThicknessTexture, SpecularTexture, SpecularColorTexture, ClearcoatTexture, ClearcoatRoughnessTexture,
            ClearcoatNormalTexture, SheenColorTexture, SheenRoughnessTexture, IridescenceTexture, IridescenceThicknessTexture,
            AnisotropyTexture, GlossinessTexture, DiffuseTransmissionTexture, DiffuseTransmissionColorTexture
        ];
        foreach (var reference in all)
            if (reference is not null) yield return reference;
    }
}
