using System.Text.Json;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.Formats.Gltf;

public sealed partial class GltfWriter
{
    // A material read from KHR_materials_pbrSpecularGlossiness with a glossiness texture cannot be expressed in
    // metallic-roughness: write the extension back (readers prefer it), keeping metallic-roughness as the fallback.
    private static bool NeedsSpecularGlossiness(Material m) => m.GlossinessTexture is not null;

    private void WriteSpecularGlossiness(Utf8JsonWriter w, Material m)
    {
        w.WriteStartObject(GltfExtensions.MaterialsPbrSpecularGlossiness);
        WriteArray(w, "diffuseFactor", [m.BaseColorFactor.X, m.BaseColorFactor.Y, m.BaseColorFactor.Z, m.BaseColorFactor.W]);
        var specular = m.SpecularColorFactor * GltfReader.DielectricF0;
        WriteArray(w, "specularFactor", [specular.X, specular.Y, specular.Z]);
        w.WriteNumber("glossinessFactor", 1 - m.RoughnessFactor);
        WriteTextureInfo(w, "diffuseTexture", m.BaseColorTexture);
        WriteTextureInfo(w, "specularGlossinessTexture", m.GlossinessTexture);
        w.WriteEndObject();
    }
}
