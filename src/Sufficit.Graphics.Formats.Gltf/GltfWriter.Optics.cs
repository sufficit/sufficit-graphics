using System.Text.Json;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.Formats.Gltf;

public sealed partial class GltfWriter
{
    // Body of KHR_materials_iridescence, KHR_materials_anisotropy, KHR_materials_dispersion or
    // KHR_materials_diffuse_transmission (the caller opens it).
    private void WriteOpticalExtension(Utf8JsonWriter w, string name, Material m)
    {
        switch (name)
        {
            case GltfExtensions.MaterialsIridescence:
                w.WriteNumber("iridescenceFactor", m.IridescenceFactor);
                WriteTextureInfo(w, "iridescenceTexture", m.IridescenceTexture);
                w.WriteNumber("iridescenceIor", m.IridescenceIor);
                w.WriteNumber("iridescenceThicknessMinimum", m.IridescenceThicknessMinimum);
                w.WriteNumber("iridescenceThicknessMaximum", m.IridescenceThicknessMaximum);
                WriteTextureInfo(w, "iridescenceThicknessTexture", m.IridescenceThicknessTexture);
                break;
            case GltfExtensions.MaterialsAnisotropy:
                w.WriteNumber("anisotropyStrength", m.AnisotropyStrength);
                w.WriteNumber("anisotropyRotation", m.AnisotropyRotation);
                WriteTextureInfo(w, "anisotropyTexture", m.AnisotropyTexture);
                break;
            case GltfExtensions.MaterialsDiffuseTransmission:
                w.WriteNumber("diffuseTransmissionFactor", m.DiffuseTransmissionFactor);
                WriteTextureInfo(w, "diffuseTransmissionTexture", m.DiffuseTransmissionTexture);
                var color = m.DiffuseTransmissionColorFactor;
                WriteArray(w, "diffuseTransmissionColorFactor", [color.X, color.Y, color.Z]);
                WriteTextureInfo(w, "diffuseTransmissionColorTexture", m.DiffuseTransmissionColorTexture);
                break;
            default:
                w.WriteNumber("dispersion", m.Dispersion);
                break;
        }
    }
}
