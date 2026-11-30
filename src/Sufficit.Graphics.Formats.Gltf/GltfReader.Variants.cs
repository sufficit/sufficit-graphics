using System.Text.Json;

namespace Sufficit.Graphics.Formats.Gltf;

public sealed partial class GltfReader
{
    // KHR_materials_variants: the variant names at the root.
    private void ReadVariants()
    {
        if (Root(GltfExtensions.MaterialsVariants) is not { } root || !root.TryGetProperty("variants", out var variants)
            || variants.ValueKind != JsonValueKind.Array) return;
        var index = 0;
        foreach (var variant in variants.EnumerateArray())
        {
            _scene.MaterialVariants.Add(Name(variant) ?? $"variant {index}");
            index++;
        }
    }

    // KHR_materials_variants: the materials of one primitive per variant.
    private void ReadVariantMappings(JsonElement item, MeshPrimitive primitive)
    {
        if (Extension(item, GltfExtensions.MaterialsVariants) is not { } extension || !extension.TryGetProperty("mappings", out var mappings)
            || mappings.ValueKind != JsonValueKind.Array) return;
        foreach (var entry in mappings.EnumerateArray())
        {
            var material = Index(entry, "material") ?? throw new GltfException("A KHR_materials_variants mapping has no material.");
            if (material < 0 || material >= _materials.Length) throw new GltfException($"Reference materials[{material}] does not exist.");
            var variants = new List<int>();
            if (entry.TryGetProperty("variants", out var list) && list.ValueKind == JsonValueKind.Array)
                foreach (var value in list.EnumerateArray())
                {
                    var variant = value.GetInt32();
                    if (variant < 0 || variant >= _scene.MaterialVariants.Count)
                        throw new GltfException($"Reference KHR_materials_variants variants[{variant}] does not exist.");
                    variants.Add(variant);
                }
            primitive.VariantMappings.Add(new MaterialVariantMapping(_materials[material], variants) { Name = Name(entry) });
        }
    }
}
