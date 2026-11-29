using System.Numerics;
using System.Text.Json;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.Formats.Gltf;

public sealed partial class GltfReader
{
    /// <summary>Dielectric F0 of the default index of refraction (1.5), which KHR_materials_specular colours scale.</summary>
    internal const float DielectricF0 = .04f;

    // KHR_materials_pbrSpecularGlossiness as metallic-roughness: diffuse becomes the base colour of a dielectric whose
    // KHR_materials_specular colour gives F0 = specular (the colour is divided by the 0.04 it multiplies), and roughness
    // is one minus glossiness. The specular-glossiness texture serves as the specular colour (RGB, sRGB) and, through
    // GlossinessTexture, as glossiness (A). It takes precedence over pbrMetallicRoughness, the extension's fallback.
    private void ReadSpecularGlossiness(JsonElement extension, Material material)
    {
        var diffuse = Floats(extension, "diffuseFactor", [1, 1, 1, 1]);
        var specular = Floats(extension, "specularFactor", [1, 1, 1]);
        material.BaseColorFactor = new Vector4(diffuse[0], diffuse[1], diffuse[2], diffuse[3]);
        material.BaseColorTexture = ReadTextureInfo(extension, "diffuseTexture");
        material.MetallicFactor = 0;
        material.MetallicRoughnessTexture = null;
        material.RoughnessFactor = 1 - Float(extension, "glossinessFactor", 1);
        material.Ior = 1.5f;
        material.SpecularFactor = 1;
        material.SpecularColorFactor = new Vector3(specular[0], specular[1], specular[2]) / DielectricF0;
        material.SpecularColorTexture = ReadTextureInfo(extension, "specularGlossinessTexture");
        material.GlossinessTexture = ReadTextureInfo(extension, "specularGlossinessTexture");
    }
}
