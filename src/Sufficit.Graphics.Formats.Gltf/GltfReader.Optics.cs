using System.Text.Json;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.Formats.Gltf;

public sealed partial class GltfReader
{
    // KHR_materials_iridescence, KHR_materials_anisotropy, KHR_materials_dispersion and KHR_materials_diffuse_transmission.
    private void ReadOpticalExtensions(JsonElement element, Material material)
    {
        if (Extension(element, GltfExtensions.MaterialsIridescence) is { } iridescence)
        {
            material.IridescenceFactor = Float(iridescence, "iridescenceFactor", 0);
            material.IridescenceTexture = ReadTextureInfo(iridescence, "iridescenceTexture");
            material.IridescenceIor = Float(iridescence, "iridescenceIor", 1.3f);
            material.IridescenceThicknessMinimum = Float(iridescence, "iridescenceThicknessMinimum", 100);
            material.IridescenceThicknessMaximum = Float(iridescence, "iridescenceThicknessMaximum", 400);
            material.IridescenceThicknessTexture = ReadTextureInfo(iridescence, "iridescenceThicknessTexture");
        }
        if (Extension(element, GltfExtensions.MaterialsAnisotropy) is { } anisotropy)
        {
            material.AnisotropyStrength = Float(anisotropy, "anisotropyStrength", 0);
            material.AnisotropyRotation = Float(anisotropy, "anisotropyRotation", 0);
            material.AnisotropyTexture = ReadTextureInfo(anisotropy, "anisotropyTexture");
        }
        if (Extension(element, GltfExtensions.MaterialsDispersion) is { } dispersion)
            material.Dispersion = Float(dispersion, "dispersion", 0);
        if (Extension(element, GltfExtensions.MaterialsDiffuseTransmission) is { } diffuse)
        {
            material.DiffuseTransmissionFactor = Float(diffuse, "diffuseTransmissionFactor", 0);
            material.DiffuseTransmissionTexture = ReadTextureInfo(diffuse, "diffuseTransmissionTexture");
            var color = Floats(diffuse, "diffuseTransmissionColorFactor", [1, 1, 1]);
            material.DiffuseTransmissionColorFactor = new System.Numerics.Vector3(color[0], color[1], color[2]);
            material.DiffuseTransmissionColorTexture = ReadTextureInfo(diffuse, "diffuseTransmissionColorTexture");
        }
    }
}
