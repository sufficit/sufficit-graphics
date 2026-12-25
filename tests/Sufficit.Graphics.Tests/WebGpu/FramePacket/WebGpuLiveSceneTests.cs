using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

/// <summary>Scenes change after the first upload: the builder follows them and only new resources are registered.</summary>
public class WebGpuLiveSceneTests
{
    private static readonly OrbitCamera Camera = new() { Target = Vector3.Zero, Radius = 30, Beta = .6f, Far = 500 };

    private static PacketReader Frame(FrameBuilder builder) => new(builder.Build(Camera, 1, new SceneLighting()));

    [Fact]
    public void AddedNodesAreDrawnAndOnlyTheirResourcesAreNew()
    {
        var scene = new Scene();
        scene.Add(TestScenes.Ball("a", new(-3, 0, 0)));
        var resources = new GpuResources(scene);
        var builder = new FrameBuilder(scene, resources);
        Assert.Equal(1, Frame(builder).Header(1));
        var (meshes, materials, pipelines) = (resources.Meshes.Count, resources.Materials.Count, resources.Pipelines.Count);

        var glass = new Material { Name = "glass", AlphaMode = AlphaMode.Blend, BaseColorFactor = new(1, 1, 1, .4f) };
        var added = scene.Add(TestScenes.Ball("b", new(3, 0, 0), glass));
        builder.Sync();
        // Registered before the frame is built, so the renderer can upload them first.
        Assert.Equal(meshes + 1, resources.Meshes.Count);
        Assert.Equal(materials + 1, resources.Materials.Count);
        Assert.Equal(pipelines + 1, resources.Pipelines.Count);
        var p = Frame(builder);
        Assert.Equal(2, p.Header(1));
        Assert.Equal(1, p.Header(2));              // only the new object is sent
        Assert.Contains((uint)resources.MeshId(added.Mesh!.Primitives[0]), p.Draws(1));

        // A child under an existing node and a light are structure changes too.
        added.AddChild(TestScenes.Ball("c", new(0, 3, 0)));
        scene.Add(new Node("lamp") { Translation = new(0, 5, 0), Light = new Light { Kind = LightKind.Point } });
        Assert.Equal(3, Frame(builder).Header(1));
        Assert.Equal(0, Frame(builder).Header(2));
    }

    [Fact]
    public void RemovedNodesDisappearAndTheirSlotsAreReused()
    {
        var scene = new Scene();
        for (var i = 0; i < 4; i++) scene.Add(TestScenes.Ball($"n{i}", new(i * 3 - 4, 0, 0)));
        var builder = new FrameBuilder(scene, new GpuResources(scene));
        Assert.Equal(4, Frame(builder).Header(1));

        scene.Nodes.RemoveAt(1);
        var p = Frame(builder);
        Assert.Equal(3, p.Header(1));
        Assert.DoesNotContain(1u, p.DrawSlots());

        scene.Add(TestScenes.Ball("new", new(0, 4, 0)));
        p = Frame(builder);
        Assert.Equal(4, p.Header(1));
        Assert.Contains(1u, p.DrawSlots());       // the freed slot, not a fifth one
        Assert.Equal(64, p.Header(18));
        Assert.Equal([1], p.Updated.Keys);
    }

    [Fact]
    public void ReplacingAMeshOrAMaterialIsPickedUp()
    {
        var scene = new Scene();
        var node = scene.Add(TestScenes.Ball("a", Vector3.Zero));
        var resources = new GpuResources(scene);
        var builder = new FrameBuilder(scene, resources);
        var before = Frame(builder).Draws(1)[0];

        node.Mesh = MeshBuilder.ToMesh("box", MeshBuilder.Box(new(1, 1, 1)));
        var p = Frame(builder);
        Assert.NotEqual(before, p.Draws(1)[0]);
        Assert.Equal((uint)resources.MeshId(node.Mesh.Primitives[0]), p.Draws(1)[0]);

        var paint = new Material { Name = "paint", BaseColorFactor = new(1, 0, 0, 1) };
        node.Mesh.Primitives[0].Material = paint;
        p = Frame(builder);
        Assert.Equal((uint)resources.MaterialId(paint), p.Draws(2)[0]);
        Assert.NotEqual(resources.MaterialId(null), resources.MaterialId(paint));
    }

    [Fact]
    public void EditedMaterialsAreFlaggedForUploadAndGetTheirPipeline()
    {
        var paint = new Material { Name = "paint", BaseColorFactor = new(1, 0, 0, 1) };
        var scene = new Scene();
        scene.Add(TestScenes.Ball("a", Vector3.Zero, paint));
        var resources = new GpuResources(scene);
        var builder = new FrameBuilder(scene, resources);
        Frame(builder);
        Assert.Empty(resources.ChangedMaterials);
        var id = resources.MaterialId(paint);

        paint.BaseColorFactor = new(0, 0, 1, 1);
        builder.Sync();
        Assert.Equal([id], resources.ChangedMaterials);
        Assert.Equal(1f, System.Runtime.InteropServices.MemoryMarshal.Cast<byte, float>(resources.Materials[id].Uniform)[2]);
        Frame(builder);
        resources.ChangedMaterials.Clear();

        // Unchanged materials cost nothing and flag nothing.
        Frame(builder);
        Assert.Empty(resources.ChangedMaterials);

        // Alpha blending needs another pipeline: it is registered before the frame that uses it.
        var pipelines = resources.Pipelines.Count;
        paint.AlphaMode = AlphaMode.Blend;
        builder.Sync();
        Assert.Equal(pipelines + 1, resources.Pipelines.Count);
        var p = Frame(builder);
        Assert.Equal((uint)(resources.Pipelines.Count - 1), p.Draws(0)[0]);
        Assert.Equal(0, p.Header(14));             // no opaque draw left
    }

    [Theory]
    [InlineData(AlphaMode.Opaque, 0f, true)]
    [InlineData(AlphaMode.Blend, 0f, true)]
    [InlineData(AlphaMode.Mask, 0f, false)]      // the alpha decides the holes of the shadow
    [InlineData(AlphaMode.Opaque, .5f, false)]   // the colour tints the light that passes
    public void AColourEditKeepsTheShadowMapsUnlessTheyDependOnIt(AlphaMode mode, float transmission, bool kept)
    {
        var paint = new Material { AlphaMode = mode, TransmissionFactor = transmission, BaseColorFactor = new(1, 0, 0, .9f) };
        var scene = new Scene();
        scene.Add(TestScenes.Ball("a", Vector3.Zero, paint));
        scene.Add(TestScenes.Ball("caster", new(3, 0, 0)));
        var resources = new GpuResources(scene);
        var builder = new FrameBuilder(scene, resources);
        Assert.True(Frame(builder).Header(5) > 0);
        Frame(builder);
        Assert.Equal(0, Frame(builder).Header(5));   // steady: every shadow layer is reused
        resources.ChangedMaterials.Clear();

        paint.BaseColorFactor = new(0, 0, 1, .8f);
        var shadowDraws = Frame(builder).Header(5);
        Assert.Equal([resources.MaterialId(paint)], resources.ChangedMaterials);
        Assert.Equal(kept, shadowDraws == 0);

        // Any other edit still rebuilds the draw items.
        paint.DoubleSided = !paint.DoubleSided;
        Assert.True(Frame(builder).Header(5) > 0);
    }

    [Theory]
    [InlineData(AlphaMode.Opaque, true)]
    [InlineData(AlphaMode.Blend, true)]
    [InlineData(AlphaMode.Mask, false)]          // the holes of the shadow move with the texture
    public void AScrollingTextureKeepsTheShadowMapsUnlessTheyDependOnIt(AlphaMode mode, bool kept)
    {
        var image = Image.FromPixels(1, 1, new byte[] { 128, 128, 255, 255 }, name: "ripples");
        var ripples = new TextureReference { Texture = new Texture { Image = image }, Transform = new(Vector2.Zero, 0, new(2, 2)) };
        var water = new Material { AlphaMode = mode, NormalTexture = ripples };
        var scene = new Scene();
        scene.Add(TestScenes.Ball("a", Vector3.Zero, water));
        scene.Add(TestScenes.Ball("caster", new(3, 0, 0)));
        var resources = new GpuResources(scene);
        var builder = new FrameBuilder(scene, resources);
        Frame(builder);
        Frame(builder);
        Assert.Equal(0, Frame(builder).Header(5));
        resources.ChangedMaterials.Clear();

        ripples.Transform = new(new(.25f, -.5f), 0, new(2, 2));
        var shadowDraws = Frame(builder).Header(5);
        Assert.Equal([resources.MaterialId(water)], resources.ChangedMaterials);
        Assert.Equal(kept, shadowDraws == 0);

        // Another scale is not a scroll: the draw items are rebuilt.
        ripples.Transform = new(new(.25f, -.5f), 0, new(3, 3));
        Assert.True(Frame(builder).Header(5) > 0);
    }

    [Fact]
    public void RootsOfTheSourceSceneAreMirroredAheadOfRendererHelpers()
    {
        var source = new Scene();
        source.Add(TestScenes.Ball("a", Vector3.Zero));
        var helper = TestScenes.Ball("sg:ground", new(0, -2, 0));
        var drawn = new Scene();
        drawn.Nodes.AddRange(source.Nodes);
        drawn.Nodes.Add(helper);
        var builder = new FrameBuilder(drawn, new GpuResources(drawn), source);
        Assert.Equal(2, Frame(builder).Header(1));

        var b = source.Add(TestScenes.Ball("b", new(3, 0, 0)));
        Assert.Equal(3, Frame(builder).Header(1));
        Assert.Equal([source.Nodes[0], b, helper], drawn.Nodes);

        source.Nodes.Clear();
        Assert.Equal(1, Frame(builder).Header(1));
        Assert.Equal([helper], drawn.Nodes);
    }
}
