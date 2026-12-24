using System.Numerics;

namespace Sufficit.Graphics.Assets;

/// <summary>Metallic-roughness PBR material, the glTF 2.0 core model.</summary>
public sealed partial class Material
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
    /// <summary>
    /// Layered heightfield terrain (C30): tiling layers blended by a splat texture replace the base colour, normal and
    /// metallic-roughness maps. Null (the default) for an ordinary material. Not part of glTF.
    /// </summary>
    public TerrainLayers? Terrain { get; set; }
    /// <summary>
    /// How strongly the mesh bends with the wind: 0 rigid (default), about 0.3 for trunks, 1 for foliage and grass.
    /// The bend grows with the square of the height above the mesh base.
    /// </summary>
    public float WindResponse { get; set; }
    /// <summary>
    /// How far the mesh flattens under <see cref="Scene.Presses"/>: 0 rigid (default), 1 down to the ground. Meant for
    /// ground cover up to about half a metre tall.
    /// </summary>
    public float PressResponse { get; set; }
    /// <summary>
    /// Distance (m, horizontal) from <see cref="Scene.GroundCoverCenter"/> at which ground cover has sunk
    /// <see cref="GroundCoverDepth"/> into the ground; it starts at 64% of it. 0 (default) keeps the mesh in place.
    /// </summary>
    public float GroundCoverRange { get; set; }
    /// <summary>How far (m) the mesh sinks at <see cref="GroundCoverRange"/>: at least the height of its tallest blade.</summary>
    public float GroundCoverDepth { get; set; }
    /// <summary>
    /// Distance (m, horizontal) within which a shorter layer covers the same ground: blades keep 76% of their height there and
    /// grow back to full height between 72% and 100% of it. 0 (default) is off. When set, the mesh must carry each vertex's
    /// height (m) above its own root in the X of its second UV set, and blades shrink to that root at
    /// <see cref="GroundCoverRange"/> instead of sinking <see cref="GroundCoverDepth"/>.
    /// </summary>
    public float GroundCoverInnerRange { get; set; }
    /// <summary>
    /// Distance (m, horizontal) at which a far layer has grown to full height; it grows from its roots between 64% and 100% of it,
    /// where a near layer with this <see cref="GroundCoverRange"/> shrinks. Blades shrink back between 76% and 100% of their own
    /// range. 0 (default) is off. It needs the same second UV set as <see cref="GroundCoverInnerRange"/>, which it overrides.
    /// </summary>
    public float GroundCoverStart { get; set; }
    /// <summary>How much rain darkens the albedo (porosity): 0 metal or glass, 0.5 wood or stone, 1 soil or fabric.</summary>
    public float Porosity { get; set; } = .5f;
    /// <summary>Ignore lighting (KHR_materials_unlit).</summary>
    public bool Unlit { get; set; }

    /// <summary>Index of refraction (KHR_materials_ior); 1.5 gives the usual 4% dielectric reflectance.</summary>
    public float Ior { get; set; } = 1.5f;
    /// <summary>Strength of the dielectric specular reflection (KHR_materials_specular).</summary>
    public float SpecularFactor { get; set; } = 1;
    /// <summary>Linear tint of the dielectric specular reflection at normal incidence (KHR_materials_specular).</summary>
    public Vector3 SpecularColorFactor { get; set; } = Vector3.One;
    /// <summary>Clear coat layer strength, 0..1 (KHR_materials_clearcoat).</summary>
    public float ClearcoatFactor { get; set; }
    /// <summary>Roughness of the clear coat layer.</summary>
    public float ClearcoatRoughnessFactor { get; set; }
    /// <summary>Linear sheen colour for cloth (KHR_materials_sheen); black disables sheen.</summary>
    public Vector3 SheenColorFactor { get; set; }
    /// <summary>Sheen roughness.</summary>
    public float SheenRoughnessFactor { get; set; }
    /// <summary>Fraction of light transmitted through the surface, 0..1 (KHR_materials_transmission).</summary>
    public float TransmissionFactor { get; set; }
    /// <summary>Thickness of the volume in the mesh's units (KHR_materials_volume); 0 is thin-walled.</summary>
    public float ThicknessFactor { get; set; }
    /// <summary>Distance light travels before reaching <see cref="AttenuationColor"/>; infinity means no absorption.</summary>
    public float AttenuationDistance { get; set; } = float.PositiveInfinity;
    /// <summary>Colour white light becomes after <see cref="AttenuationDistance"/> inside the volume.</summary>
    public Vector3 AttenuationColor { get; set; } = Vector3.One;

    /// <summary>Extensions or properties the importer kept but did not model.</summary>
    public Dictionary<string, string> Extras { get; private set; } = new(StringComparer.Ordinal);
}
