using System.Numerics;

namespace Sufficit.Graphics.Assets;

/// <summary>Metallic-roughness PBR material, the glTF 2.0 core model.</summary>
public sealed class Material
{
    /// <summary>Optional name.</summary>
    public string? Name { get; set; }
    /// <summary>Linear RGBA base colour factor.</summary>
    public Vector4 BaseColorFactor { get; set; } = Vector4.One;
    /// <summary>Base colour texture (sRGB).</summary>
    public TextureReference? BaseColorTexture { get; set; }
    /// <summary>Metalness, 0..1.</summary>
    public float MetallicFactor { get; set; } = 1;
    /// <summary>Perceptual roughness, 0..1.</summary>
    public float RoughnessFactor { get; set; } = 1;
    /// <summary>Metal in B, roughness in G (linear).</summary>
    public TextureReference? MetallicRoughnessTexture { get; set; }
    /// <summary>Tangent-space normal map; <see cref="TextureReference.Scale"/> is the normal scale.</summary>
    public TextureReference? NormalTexture { get; set; }
    /// <summary>Ambient occlusion in R; <see cref="TextureReference.Scale"/> is the strength.</summary>
    public TextureReference? OcclusionTexture { get; set; }
    /// <summary>Emissive texture (sRGB).</summary>
    public TextureReference? EmissiveTexture { get; set; }
    /// <summary>Linear emissive colour.</summary>
    public Vector3 EmissiveFactor { get; set; }
    /// <summary>Multiplier from KHR_materials_emissive_strength.</summary>
    public float EmissiveStrength { get; set; } = 1;
    /// <summary>Alpha interpretation.</summary>
    public AlphaMode AlphaMode { get; set; }
    /// <summary>Alpha test threshold used by <see cref="AlphaMode.Mask"/>.</summary>
    public float AlphaCutoff { get; set; } = .5f;
    /// <summary>Render back faces too.</summary>
    public bool DoubleSided { get; set; }
    /// <summary>Ignore lighting (KHR_materials_unlit).</summary>
    public bool Unlit { get; set; }

    /// <summary>Extensions or properties the importer kept but did not model.</summary>
    public Dictionary<string, string> Extras { get; } = new(StringComparer.Ordinal);
}
