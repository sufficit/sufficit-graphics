using System.Text.Json;

namespace Sufficit.Graphics.Formats.Gltf;

public sealed partial class GltfWriter
{
    // Variant names are written when the scene has any; mappings that point past them are dropped (invalid glTF).
    private bool WritesVariants => _scene.MaterialVariants.Count > 0;

    // The root "extensions" object: punctual lights and the variant names.
    private void WriteRootExtensions(Utf8JsonWriter w)
    {
        if (_lights.Count == 0 && !WritesVariants) return;
        w.WriteStartObject("extensions");
        if (_lights.Count > 0) WriteLights(w);
        if (WritesVariants) WriteVariants(w);
        w.WriteEndObject();
    }

    private void WriteVariants(Utf8JsonWriter w)
    {
        w.WriteStartObject(GltfExtensions.MaterialsVariants);
        w.WriteStartArray("variants");
        foreach (var name in _scene.MaterialVariants)
        {
            w.WriteStartObject();
            w.WriteString("name", name);
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteEndObject();
    }

    private void WriteVariantMappings(Utf8JsonWriter w, MeshPrimitive primitive)
    {
        if (!WritesVariants || primitive.VariantMappings.Count == 0) return;
        w.WriteStartObject("extensions");
        w.WriteStartObject(GltfExtensions.MaterialsVariants);
        w.WriteStartArray("mappings");
        foreach (var mapping in primitive.VariantMappings)
        {
            w.WriteStartObject();
            w.WriteNumber("material", _ids[mapping.Material]);
            w.WriteStartArray("variants");
            foreach (var variant in mapping.Variants)
                if (variant >= 0 && variant < _scene.MaterialVariants.Count) w.WriteNumberValue(variant);
            w.WriteEndArray();
            if (mapping.Name is { } name) w.WriteString("name", name);
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteEndObject();
        w.WriteEndObject();
    }
}
