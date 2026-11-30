namespace Sufficit.Graphics.Formats.Gltf;

/// <summary>Extension names understood by the reader and writer.</summary>
public static class GltfExtensions
{
    /// <summary>Punctual lights.</summary>
    public const string LightsPunctual = "KHR_lights_punctual";
    /// <summary>UV transforms.</summary>
    public const string TextureTransform = "KHR_texture_transform";
    /// <summary>Unlit materials.</summary>
    public const string MaterialsUnlit = "KHR_materials_unlit";
    /// <summary>Emissive strength.</summary>
    public const string EmissiveStrength = "KHR_materials_emissive_strength";
    /// <summary>Quantized attributes.</summary>
    public const string MeshQuantization = "KHR_mesh_quantization";
    /// <summary>WebP textures.</summary>
    public const string TextureWebp = "EXT_texture_webp";
    /// <summary>KTX2/Basis Universal textures (passed through to the backend).</summary>
    public const string TextureBasisu = "KHR_texture_basisu";
    /// <summary>Index of refraction.</summary>
    public const string MaterialsIor = "KHR_materials_ior";
    /// <summary>Dielectric specular strength and colour.</summary>
    public const string MaterialsSpecular = "KHR_materials_specular";
    /// <summary>Clear coat layer.</summary>
    public const string MaterialsClearcoat = "KHR_materials_clearcoat";
    /// <summary>Cloth sheen.</summary>
    public const string MaterialsSheen = "KHR_materials_sheen";
    /// <summary>Thin-surface transmission.</summary>
    public const string MaterialsTransmission = "KHR_materials_transmission";
    /// <summary>Volume thickness and attenuation.</summary>
    public const string MaterialsVolume = "KHR_materials_volume";
    /// <summary>Thin-film iridescence.</summary>
    public const string MaterialsIridescence = "KHR_materials_iridescence";
    /// <summary>Anisotropic specular.</summary>
    public const string MaterialsAnisotropy = "KHR_materials_anisotropy";
    /// <summary>Chromatic dispersion of refraction.</summary>
    public const string MaterialsDispersion = "KHR_materials_dispersion";
    /// <summary>Diffuse transmission through thin translucent surfaces.</summary>
    public const string MaterialsDiffuseTransmission = "KHR_materials_diffuse_transmission";
    /// <summary>Legacy specular-glossiness model, converted to metallic-roughness with KHR_materials_specular on read.</summary>
    public const string MaterialsPbrSpecularGlossiness = "KHR_materials_pbrSpecularGlossiness";
    /// <summary>Material variants: named sets of per-primitive materials (product colours and finishes).</summary>
    public const string MaterialsVariants = "KHR_materials_variants";
    /// <summary>Per-node instance transforms (translation, rotation, scale attributes), read into <see cref="Node.Instances"/>.</summary>
    public const string MeshGpuInstancing = "EXT_mesh_gpu_instancing";
    /// <summary>Draco mesh compression; needs <see cref="GltfReadOptions.DracoDecoder"/>.</summary>
    public const string DracoMeshCompression = "KHR_draco_mesh_compression";

    /// <summary>Meshopt-compressed buffer views (attributes, triangles, index sequences and filters), decoded in C#.</summary>
    public const string MeshoptCompression = "EXT_meshopt_compression";

    /// <summary>
    /// Extensions the reader can satisfy when listed in <c>extensionsRequired</c>. <see cref="DracoMeshCompression"/> is
    /// accepted in addition when a Draco decoder is configured.
    /// </summary>
    public static IReadOnlySet<string> Supported { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        LightsPunctual, TextureTransform, MaterialsUnlit, EmissiveStrength, MeshQuantization, TextureWebp, TextureBasisu,
        MaterialsIor, MaterialsSpecular, MaterialsClearcoat, MaterialsSheen, MaterialsTransmission, MaterialsVolume, MeshoptCompression,
        MaterialsPbrSpecularGlossiness, MaterialsIridescence, MaterialsAnisotropy, MaterialsDispersion, MaterialsVariants,
        MaterialsDiffuseTransmission, MeshGpuInstancing
    };
}
