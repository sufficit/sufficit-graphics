using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

// C18 T10: the inspector's model: tree rows, selection with an emissive highlight that always gives the materials back,
// material listing and readouts.
public class SceneInspectionTests
{
    private static (Scene Scene, Node Parent, Node Child, Material Red, Material Green) Scene()
    {
        var red = new Material { Name = "red", BaseColorFactor = new(1, 0, 0, 1) };
        var green = new Material { Name = "green", BaseColorFactor = new(0, 1, 0, 1) };
        var box = MeshBuilder.Box(Vector3.One, red);
        box.VariantMappings.Add(new MaterialVariantMapping(green, 0));
        var scene = new Scene();
        scene.MaterialVariants.Add("green");
        var parent = scene.Add(new Node("parent"));
        var child = parent.AddChild(new Node("child") { Mesh = MeshBuilder.ToMesh("box", box), Translation = new(1, 2, 3) });
        scene.Add(new Node("lamp") { Light = new Light { Kind = LightKind.Point, Intensity = 5 } });
        return (scene, parent, child, red, green);
    }

    [Fact]
    public void TheHighlightIsAnEmissiveCloneAndTheOriginalComesBack()
    {
        var (scene, _, child, red, _) = Scene();
        var inspection = new SceneInspection(scene);
        var primitive = child.Mesh!.Primitives[0];
        inspection.Select(child);
        Assert.NotSame(red, primitive.Material);
        Assert.Equal(SceneInspection.HighlightColor, primitive.Material!.EmissiveFactor);
        Assert.Null(primitive.Material.EmissiveTexture);
        Assert.Equal(red.BaseColorFactor, primitive.Material.BaseColorFactor);
        Assert.Same(red, inspection.Unhighlighted(primitive));
        inspection.Select(null);
        Assert.Same(red, primitive.Material);
        Assert.Null(inspection.Selected);
    }

    [Fact]
    public void AVariantChosenWhileSelectedIsKept()
    {
        var (scene, _, child, _, green) = Scene();
        var inspection = new SceneInspection(scene);
        var primitive = child.Mesh!.Primitives[0];
        inspection.Select(child);
        // Outside the inspector: the variant replaces the clone, and clearing the selection must not undo it.
        scene.SelectVariant(0);
        inspection.Select(null);
        Assert.Same(green, primitive.Material);
        // Through the inspector: the selection is highlighted again from the new material.
        scene.ResetVariant();
        inspection.Select(child);
        inspection.WithoutHighlight(() => scene.SelectVariant(0));
        Assert.Same(green, inspection.Unhighlighted(primitive));
        Assert.Equal(green.BaseColorFactor, primitive.Material!.BaseColorFactor);
        inspection.Unhighlight();
        Assert.Same(green, primitive.Material);
    }

    [Fact]
    public void TheHighlightIsUploadedLikeAnyMaterialEdit()
    {
        var (scene, _, child, _, _) = Scene();
        var resources = new GpuResources(scene);
        var frame = new FrameBuilder(scene, resources, scene);
        frame.Build(new OrbitCamera(), 1, new SceneLighting());
        var before = resources.Materials.Count;
        new SceneInspection(scene).Select(child);
        // The next frame picks the clone up (Sync runs once per frame).
        frame.Build(new OrbitCamera(), 1, new SceneLighting());
        Assert.Equal(before + 1, resources.Materials.Count);
    }

    [Fact]
    public void RowsFollowTheExpandedBranchesUpToTheLimit()
    {
        var (scene, parent, child, _, _) = Scene();
        var inspection = new SceneInspection(scene);
        Assert.Equal(["parent", "lamp"], inspection.Rows(10, out _).Select(r => r.Node.Name));
        inspection.Toggle(parent);
        Assert.Equal([("parent", 0), ("child", 1), ("lamp", 0)], inspection.Rows(10, out _).Select(r => (r.Node.Name, r.Depth)));
        Assert.Equal(2, inspection.Rows(2, out var hidden).Count);
        Assert.Equal(1, hidden);
        // Selecting a node shows it: its ancestors expand.
        inspection.Toggle(parent);
        inspection.Select(child);
        Assert.Contains(inspection.Rows(10, out _), r => r.Node == child);
    }

    [Fact]
    public void MaterialsAndLightsAreListedOnceWithoutClones()
    {
        var (scene, _, child, red, green) = Scene();
        var inspection = new SceneInspection(scene);
        inspection.Select(child);
        Assert.Equal([red, green], inspection.Materials());
        Assert.Equal(["lamp"], inspection.Lights().Select(n => n.Name));
    }

    [Fact]
    public void ReadoutsDescribeTransformsPrimitivesAndTextures()
    {
        var (_, _, child, _, _) = Scene();
        child.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2);
        var (translation, rotation, scale, world) = SceneInspection.Transform(child);
        Assert.Equal(("1, 2, 3", "0, 90, 0", "1, 1, 1", "1, 2, 3"), (translation, rotation, scale, world));
        var euler = SceneInspection.EulerDegrees(Quaternion.CreateFromYawPitchRoll(0, 0.5f, 0));
        Assert.Equal(0.5f * 180 / MathF.PI, euler.X, 3);
        Assert.StartsWith("12 triangles · 24 vertices · normals", SceneInspection.Primitive(child.Mesh!.Primitives[0]));
        var png = new byte[33];
        new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G' }.CopyTo(png, 0);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(16), 512);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(20), 256);
        var material = new Material { NormalTexture = new TextureReference { Texture = new Texture { Image = new Image { Data = png } }, TexCoord = 1 } };
        Assert.Equal([("normal", "512×256 image/png, uv1")], SceneInspection.Textures(material));
        Assert.Equal("#ff8000", SceneInspection.Css(new(1, .2158605f, 0)));
    }
}
