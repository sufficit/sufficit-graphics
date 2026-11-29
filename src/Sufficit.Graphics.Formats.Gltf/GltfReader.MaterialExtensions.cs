using System.Numerics;
using System.Text.Json;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.Formats.Gltf;

public sealed partial class GltfReader
{
    // KHR PBR extensions (factors; their textures are not modelled yet).
    private static void ReadPbrExtensions(JsonElement element, Material material)
    {
        if (Extension(element, GltfExtensions.MaterialsIor) is { } ior) material.Ior = Float(ior, "ior", 1.5f);
        if (Extension(element, GltfExtensions.MaterialsSpecular) is { } specular)
        {
            material.SpecularFactor = Float(specular, "specularFactor", 1);
            var color = Floats(specular, "specularColorFactor", [1, 1, 1]);
            material.SpecularColorFactor = new Vector3(color[0], color[1], color[2]);
        }
        if (Extension(element, GltfExtensions.MaterialsClearcoat) is { } clearcoat)
        {
            material.ClearcoatFactor = Float(clearcoat, "clearcoatFactor", 0);
            material.ClearcoatRoughnessFactor = Float(clearcoat, "clearcoatRoughnessFactor", 0);
        }
        if (Extension(element, GltfExtensions.MaterialsSheen) is { } sheen)
        {
            var color = Floats(sheen, "sheenColorFactor", [0, 0, 0]);
            material.SheenColorFactor = new Vector3(color[0], color[1], color[2]);
            material.SheenRoughnessFactor = Float(sheen, "sheenRoughnessFactor", 0);
        }
        if (Extension(element, GltfExtensions.MaterialsTransmission) is { } transmission)
            material.TransmissionFactor = Float(transmission, "transmissionFactor", 0);
        if (Extension(element, GltfExtensions.MaterialsVolume) is { } volume)
        {
            material.ThicknessFactor = Float(volume, "thicknessFactor", 0);
            material.AttenuationDistance = Float(volume, "attenuationDistance", float.PositiveInfinity);
            var color = Floats(volume, "attenuationColor", [1, 1, 1]);
            material.AttenuationColor = new Vector3(color[0], color[1], color[2]);
        }
    }
}
