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

    /// <summary>Extensions the reader can satisfy when listed in <c>extensionsRequired</c>.</summary>
    public static IReadOnlySet<string> Supported { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        LightsPunctual, TextureTransform, MaterialsUnlit, EmissiveStrength, MeshQuantization, TextureWebp, TextureBasisu
    };
}
