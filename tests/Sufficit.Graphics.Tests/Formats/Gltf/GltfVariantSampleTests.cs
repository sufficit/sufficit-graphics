using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Formats.Gltf;

namespace Sufficit.Graphics.Tests;

/// <summary>The Khronos KHR_materials_variants samples: every variant switches materials and survives a round trip.</summary>
[Trait(TestCategory.Name, TestCategory.Samples)]
public class GltfVariantSampleTests
{
    [SkippableTheory]
    [InlineData("MaterialsVariantsShoe", "midnight,beach,street")]
    [InlineData("GlamVelvetSofa", "Champagne,Navy,Gray,Black,Pale Pink")]
    [InlineData("SheenChair", "Mango Velvet,Peacock Velvet")]
    [InlineData("DragonAttenuation", "Attenuation,Surface Color")]
    public void EveryVariantSwitchesMaterialsAndRoundTrips(string model, string names)
    {
        var path = SampleAssets.Require("khronos", model, "glTF-Binary", model + ".glb");
        var scene = GltfReader.Load(path);
        Assert.Equal(names.Split(','), scene.MaterialVariants);
        var mapped = scene.Meshes.SelectMany(m => m.Primitives).Where(p => p.VariantMappings.Count > 0).ToArray();
        Assert.NotEmpty(mapped);
        var defaults = mapped.Select(p => p.Material).ToArray();
        var seen = new HashSet<string>();
        for (var v = 0; v < scene.MaterialVariants.Count; v++)
        {
            scene.SelectVariant(v);
            // Each variant draws its mapped materials (or the default where a primitive does not list it).
            foreach (var primitive in mapped) Assert.Same(primitive.MaterialFor(v), primitive.Material);
            seen.Add(string.Join("|", mapped.Select(p => scene.Materials.IndexOf(p.Material!))));
        }
        Assert.Equal(scene.MaterialVariants.Count, seen.Count);
        scene.ResetVariant();
        Assert.Equal(defaults, mapped.Select(p => p.Material));

        // Read, write, read: the same variants, the same mappings by material name, the same defaults.
        scene.SelectVariant(scene.MaterialVariants.Count - 1);
        var again = GltfReader.Read(GltfWriter.ToGlb(scene));
        Assert.Equal(scene.MaterialVariants, again.MaterialVariants);
        var copies = again.Meshes.SelectMany(m => m.Primitives).Where(p => p.VariantMappings.Count > 0).ToArray();
        Assert.Equal(Describe(scene, mapped), Describe(again, copies));
        Assert.Equal(defaults.Select(m => m?.Name), copies.Select(p => p.Material?.Name));
    }

    // Materials by name and position among the scene's materials of the same name (sample materials can share names).
    private static string[] Describe(Scene scene, MeshPrimitive[] primitives)
    {
        string Id(Material? m) => m is null ? "-" : $"{m.Name}#{scene.Materials.Where(x => x.Name == m.Name).ToList().IndexOf(m)}";
        return [.. primitives.Select(p => Id(p.DefaultMaterial) + ": " + string.Join(", ", p.VariantMappings.Select(m => $"{Id(m.Material)} [{string.Join(" ", m.Variants)}]")))];
    }
}
