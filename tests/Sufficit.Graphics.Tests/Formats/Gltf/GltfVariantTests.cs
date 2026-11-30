using System.Text;
using System.Text.Json;
using Sufficit.Graphics.Formats.Gltf;

namespace Sufficit.Graphics.Tests;

/// <summary>KHR_materials_variants in the glTF reader and writer.</summary>
public class GltfVariantTests
{
    [Fact]
    public void VariantsAndMappingsSurviveAWriteAndARead()
    {
        var (scene, _, _, _) = MaterialVariantTests.Product();
        var read = GltfReader.Read(GltfWriter.ToGlb(scene));
        Assert.Equal(["red", "green", "blue"], read.MaterialVariants);
        var mesh = read.Nodes[0].Mesh!;
        var (body, sole) = (mesh.Primitives[0], mesh.Primitives[1]);
        Assert.Equal("red", body.Material!.Name);
        Assert.Equal(["red", "green", "blue"], body.VariantMappings.Select(m => m.Material.Name));
        Assert.Equal([[0], [1], [2]], body.VariantMappings.Select(m => m.Variants.ToArray()));
        Assert.Equal("night", body.VariantMappings[2].Name);
        Assert.Equal("gum", Assert.Single(sole.VariantMappings).Material.Name);
        // Materials shared by the default and a mapping stay one material.
        Assert.Same(body.Material, body.VariantMappings[0].Material);
        Assert.Equal(5, read.Materials.Count);

        read.SelectVariant("blue");
        Assert.Equal(("blue", "gum"), (body.Material!.Name, sole.Material!.Name));
    }

    [Fact]
    public void WritingWhileAVariantIsSelectedKeepsTheDefaultMaterial()
    {
        var (scene, body, _, _) = MaterialVariantTests.Product();
        scene.SelectVariant(1);
        var read = GltfReader.Read(GltfWriter.ToGlb(scene));
        Assert.Equal("red", read.Nodes[0].Mesh!.Primitives[0].Material!.Name);
        Assert.Equal("green", body.Material!.Name);
        Assert.Contains(GltfExtensions.MaterialsVariants, ExtensionsUsed(GltfWriter.ToGlb(scene)));
    }

    [Fact]
    public void ScenesWithoutVariantsDoNotDeclareTheExtension()
    {
        var scene = TestScenes.Box();
        Assert.DoesNotContain(GltfExtensions.MaterialsVariants, ExtensionsUsed(GltfWriter.ToGlb(scene)));
        Assert.Empty(GltfReader.Read(GltfWriter.ToGlb(scene)).MaterialVariants);
    }

    [Fact]
    public void LightsAndVariantsShareTheRootExtensions()
    {
        var (scene, _, _, _) = MaterialVariantTests.Product();
        scene.Add(new Node("lamp") { Light = new Light { Kind = LightKind.Point, Intensity = 5 } });
        var read = GltfReader.Read(GltfWriter.ToGlb(scene));
        Assert.Equal(3, read.MaterialVariants.Count);
        Assert.Single(read.Lights);
    }

    [Fact]
    public void ARequiredVariantsExtensionIsAcceptedAndBadReferencesAreRejected()
    {
        Assert.Contains(GltfExtensions.MaterialsVariants, GltfExtensions.Supported);
        var good = Gltf("""{"material": 1, "variants": [0]}""");
        var scene = GltfReader.Read(Encoding.UTF8.GetBytes(good));
        Assert.Equal(["only"], scene.MaterialVariants);
        Assert.Equal("b", scene.Meshes[0].Primitives[0].VariantMappings[0].Material.Name);
        Assert.Throws<GltfException>(() => GltfReader.Read(Encoding.UTF8.GetBytes(Gltf("""{"material": 1, "variants": [3]}"""))));
        Assert.Throws<GltfException>(() => GltfReader.Read(Encoding.UTF8.GetBytes(Gltf("""{"material": 9, "variants": [0]}"""))));
    }

    // One triangle with materials a (default) and b, one variant, and the given mapping.
    private static string Gltf(string mapping)
    {
        var positions = Convert.ToBase64String(new float[] { 0, 0, 0, 1, 0, 0, 0, 1, 0 }.SelectMany(BitConverter.GetBytes).ToArray());
        return """
        {"asset": {"version": "2.0"}, "extensionsUsed": ["KHR_materials_variants"], "extensionsRequired": ["KHR_materials_variants"],
         "extensions": {"KHR_materials_variants": {"variants": [{"name": "only"}]}},
         "buffers": [{"byteLength": 36, "uri": "data:application/octet-stream;base64,POSITIONS"}],
         "bufferViews": [{"buffer": 0, "byteLength": 36}],
         "accessors": [{"bufferView": 0, "componentType": 5126, "count": 3, "type": "VEC3", "min": [0,0,0], "max": [1,1,0]}],
         "materials": [{"name": "a"}, {"name": "b"}],
         "meshes": [{"primitives": [{"attributes": {"POSITION": 0}, "material": 0,
           "extensions": {"KHR_materials_variants": {"mappings": [MAPPING]}}}]}],
         "nodes": [{"mesh": 0}], "scenes": [{"nodes": [0]}]}
        """.Replace("POSITIONS", positions).Replace("MAPPING", mapping);
    }

    internal static string[] ExtensionsUsed(byte[] glb)
    {
        var length = BitConverter.ToInt32(glb, 12);
        using var json = JsonDocument.Parse(glb.AsMemory(20, length));
        return json.RootElement.TryGetProperty("extensionsUsed", out var used) ? [.. used.EnumerateArray().Select(e => e.GetString()!)] : [];
    }
}
