using System.Numerics;
using System.Text.Json;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.Formats.Gltf;

public sealed partial class GltfWriter
{
    // KHR PBR extensions a material needs, by extension name.
    private static IEnumerable<string> PbrExtensions(Material m)
    {
        if (m.Ior != 1.5f) yield return GltfExtensions.MaterialsIor;
        if (m.SpecularFactor != 1 || m.SpecularColorFactor != Vector3.One) yield return GltfExtensions.MaterialsSpecular;
        if (m.ClearcoatFactor > 0) yield return GltfExtensions.MaterialsClearcoat;
        if (m.SheenColorFactor != Vector3.Zero) yield return GltfExtensions.MaterialsSheen;
        if (m.TransmissionFactor > 0) yield return GltfExtensions.MaterialsTransmission;
        if (m.ThicknessFactor > 0 || float.IsFinite(m.AttenuationDistance)) yield return GltfExtensions.MaterialsVolume;
    }

    private static void WritePbrExtensions(Utf8JsonWriter w, Material m)
    {
        foreach (var name in PbrExtensions(m))
        {
            w.WriteStartObject(name);
            switch (name)
            {
                case GltfExtensions.MaterialsIor:
                    w.WriteNumber("ior", m.Ior);
                    break;
                case GltfExtensions.MaterialsSpecular:
                    w.WriteNumber("specularFactor", m.SpecularFactor);
                    WriteArray(w, "specularColorFactor", [m.SpecularColorFactor.X, m.SpecularColorFactor.Y, m.SpecularColorFactor.Z]);
                    break;
                case GltfExtensions.MaterialsClearcoat:
                    w.WriteNumber("clearcoatFactor", m.ClearcoatFactor);
                    w.WriteNumber("clearcoatRoughnessFactor", m.ClearcoatRoughnessFactor);
                    break;
                case GltfExtensions.MaterialsSheen:
                    WriteArray(w, "sheenColorFactor", [m.SheenColorFactor.X, m.SheenColorFactor.Y, m.SheenColorFactor.Z]);
                    w.WriteNumber("sheenRoughnessFactor", m.SheenRoughnessFactor);
                    break;
                case GltfExtensions.MaterialsTransmission:
                    w.WriteNumber("transmissionFactor", m.TransmissionFactor);
                    break;
                case GltfExtensions.MaterialsVolume:
                    w.WriteNumber("thicknessFactor", m.ThicknessFactor);
                    if (float.IsFinite(m.AttenuationDistance)) w.WriteNumber("attenuationDistance", m.AttenuationDistance);
                    WriteArray(w, "attenuationColor", [m.AttenuationColor.X, m.AttenuationColor.Y, m.AttenuationColor.Z]);
                    break;
            }
            w.WriteEndObject();
        }
    }
}
