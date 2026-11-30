using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.Tests;

/// <summary>KHR_materials_variants in the core: selecting a variant reassigns materials and restores the defaults.</summary>
public class MaterialVariantTests
{
    internal static (Scene Scene, MeshPrimitive Body, MeshPrimitive Sole, Material[] Paints) Product()
    {
        var paints = new[]
        {
            new Material { Name = "red", BaseColorFactor = new(1, 0, 0, 1) },
            new Material { Name = "green", BaseColorFactor = new(0, 1, 0, 1) },
            new Material { Name = "blue", BaseColorFactor = new(0, 0, 1, 1) },
            new Material { Name = "rubber", BaseColorFactor = new(.1f, .1f, .1f, 1) },
            new Material { Name = "gum", BaseColorFactor = new(.6f, .4f, .2f, 1) }
        };
        var body = MeshBuilder.Box(new(1, 1, 1), paints[0]);
        body.VariantMappings.Add(new MaterialVariantMapping(paints[0], 0));
        body.VariantMappings.Add(new MaterialVariantMapping(paints[1], 1));
        body.VariantMappings.Add(new MaterialVariantMapping(paints[2], 2) { Name = "night" });
        var sole = MeshBuilder.Box(new(1.2f, .1f, 1.2f), paints[3]);
        // Only the third variant changes the sole; the others keep its default.
        sole.VariantMappings.Add(new MaterialVariantMapping(paints[4], 2));
        var mesh = new Mesh { Name = "shoe" };
        mesh.Primitives.Add(body);
        mesh.Primitives.Add(sole);
        var scene = new Scene();
        scene.MaterialVariants.AddRange(["red", "green", "blue"]);
        scene.Add(new Node("shoe") { Mesh = mesh });
        return (scene, body, sole, paints);
    }

    [Fact]
    public void SelectingAVariantAssignsItsMaterialsAndResetRestoresTheDefaults()
    {
        var (scene, body, sole, paints) = Product();
        Assert.Null(scene.ActiveVariant);

        Assert.Equal(1, scene.SelectVariant(1));
        Assert.Same(paints[1], body.Material);
        Assert.Same(paints[3], sole.Material);
        Assert.Equal(1, scene.ActiveVariant);
        // The default is remembered while a variant is applied (writers store it).
        Assert.Same(paints[0], body.DefaultMaterial);

        Assert.Equal(2, scene.SelectVariant(2));
        Assert.Same(paints[2], body.Material);
        Assert.Same(paints[4], sole.Material);
        Assert.Same(paints[3], sole.DefaultMaterial);

        Assert.Equal(2, scene.ResetVariant());
        Assert.Same(paints[0], body.Material);
        Assert.Same(paints[3], sole.Material);
        Assert.Null(scene.ActiveVariant);
        Assert.Same(paints[0], body.DefaultMaterial);
    }

    [Fact]
    public void VariantsAreFoundByNameAndUnknownOnesChangeNothing()
    {
        var (scene, body, _, paints) = Product();
        Assert.True(scene.SelectVariant("BLUE"));
        Assert.Same(paints[2], body.Material);
        Assert.False(scene.SelectVariant("purple"));
        Assert.Same(paints[2], body.Material);
        Assert.Equal(2, scene.ActiveVariant);
        Assert.True(scene.SelectVariant((string?)null));
        Assert.Same(paints[0], body.Material);
        Assert.Throws<ArgumentOutOfRangeException>(() => scene.SelectVariant(3));
        Assert.Throws<ArgumentOutOfRangeException>(() => scene.SelectVariant(-1));
    }

    [Fact]
    public void SelectingTheSameVariantAgainChangesNothing()
    {
        var (scene, body, _, paints) = Product();
        scene.SelectVariant(1);
        Assert.Equal(0, scene.SelectVariant(1));
        Assert.Same(paints[0], body.DefaultMaterial);
        Assert.Same(paints[1], body.MaterialFor(1));
        Assert.Same(paints[0], body.MaterialFor(null));
        Assert.Same(paints[0], body.MaterialFor(7));
    }

    [Fact]
    public void PrimitivesWithoutMappingsAndMeshesOnlyInTheListAreHandled()
    {
        var (scene, body, _, paints) = Product();
        var plain = MeshBuilder.Box(new(1, 1, 1), paints[3]);
        Assert.False(plain.ApplyVariant(1));
        Assert.Same(paints[3], plain.Material);

        // A mesh in Scene.Meshes that no node draws still switches.
        var spare = new Mesh();
        var part = MeshBuilder.Box(new(1, 1, 1), paints[3]);
        part.VariantMappings.Add(new MaterialVariantMapping(paints[1], 0, 1));
        spare.Primitives.Add(part);
        scene.Meshes.Add(spare);
        scene.SelectVariant(0);
        Assert.Same(paints[1], part.Material);
        Assert.Same(paints[0], body.Material);
    }
}
