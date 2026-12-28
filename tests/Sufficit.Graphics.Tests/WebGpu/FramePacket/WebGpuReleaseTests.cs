using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

/// <summary>Resources that the live scene no longer references are released; shared and hidden ones stay.</summary>
public class WebGpuReleaseTests
{
    private static readonly OrbitCamera Camera = new() { Target = Vector3.Zero, Radius = 30, Beta = .6f, Far = 500 };

    private static Texture Png(string name) => new() { Name = name, Image = new Image { Name = name, Data = new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G', 1 }, MimeType = "image/png" } };

    private static PacketReader Frame(FrameBuilder builder) => new(builder.Build(Camera, 1, new SceneLighting()));

    [Fact]
    public void RemovingANodeReleasesItsMeshMaterialAndTexture()
    {
        var scene = new Scene();
        scene.Add(TestScenes.Ball("kept", new(-3, 0, 0)));
        var painted = new Material { Name = "painted", BaseColorTexture = new TextureReference { Texture = Png("decal") } };
        var removed = scene.Add(TestScenes.Ball("removed", new(3, 0, 0), painted));
        var resources = new GpuResources(scene);
        var builder = new FrameBuilder(scene, resources);
        Frame(builder);
        var (mesh, material, texture) = (resources.MeshId(removed.Mesh!.Primitives[0]), resources.MaterialId(painted), 0);
        Assert.Single(resources.Textures);

        scene.Nodes.Remove(removed);
        var p = Frame(builder);
        Assert.Equal([mesh], resources.PendingMeshReleases);
        Assert.Equal([material], resources.PendingMaterialReleases);
        Assert.Equal([texture], resources.PendingTextureReleases);
        Assert.True(resources.IsMeshReleased(mesh) && resources.IsMaterialReleased(material) && resources.IsTextureReleased(texture));
        // The C# copies are dropped: the list keeps a placeholder, not the geometry or the image.
        Assert.NotSame(removed.Mesh.Primitives[0], resources.Meshes[mesh]);
        Assert.DoesNotContain((uint)mesh, p.Draws(1));
        Assert.Equal(1, p.Header(1));
    }

    [Fact]
    public void SharedAndHiddenResourcesStay()
    {
        var shared = new Material { Name = "shared" };
        var sphere = MeshBuilder.ToMesh("sphere", MeshBuilder.Sphere(1, 12, 6, shared));
        var scene = new Scene();
        var a = scene.Add(new Node("a") { Mesh = sphere });
        var b = scene.Add(new Node("b") { Translation = new(3, 0, 0), Mesh = sphere });
        var hidden = scene.Add(TestScenes.Ball("hidden", new(-3, 0, 0)));
        var resources = new GpuResources(scene);
        var builder = new FrameBuilder(scene, resources);
        Frame(builder);

        scene.Nodes.Remove(a);
        hidden.Visible = false;
        b.Translation += Vector3.UnitY;
        Frame(builder);
        Assert.Empty(resources.PendingMeshReleases);
        Assert.Empty(resources.PendingMaterialReleases);
        Assert.Empty(resources.PendingTextureReleases);
    }

    [Fact]
    public void AReleasedPrimitiveComesBackUnderANewId()
    {
        var scene = new Scene();
        scene.Add(TestScenes.Ball("kept", Vector3.Zero));
        var node = scene.Add(TestScenes.Ball("toggled", new(3, 0, 0)));
        var resources = new GpuResources(scene);
        var builder = new FrameBuilder(scene, resources);
        Frame(builder);
        var first = resources.MeshId(node.Mesh!.Primitives[0]);

        scene.Nodes.Remove(node);
        Frame(builder);
        scene.Add(node);
        var p = Frame(builder);
        var second = resources.MeshId(node.Mesh.Primitives[0]);
        Assert.NotEqual(first, second);
        Assert.Same(node.Mesh.Primitives[0], resources.Meshes[second]);
        Assert.Contains((uint)second, p.Draws(1));
        Assert.DoesNotContain((uint)first, p.Draws(1));
    }

    [Fact]
    public void ATextureDroppedByAMaterialEditIsReleased()
    {
        var material = new Material { Name = "m", BaseColorTexture = new TextureReference { Texture = Png("old") } };
        var scene = new Scene();
        scene.Add(TestScenes.Ball("a", Vector3.Zero, material));
        var resources = new GpuResources(scene);
        var builder = new FrameBuilder(scene, resources);
        Frame(builder);

        material.BaseColorTexture = new TextureReference { Texture = Png("new") };
        Frame(builder);
        Assert.Equal([0], resources.PendingTextureReleases);
        Assert.Equal(2, resources.Textures.Count);
        Assert.Contains(resources.MaterialId(material), resources.ChangedMaterials);
        Assert.Empty(resources.PendingMaterialReleases);
    }

    [Fact]
    public void TilesThatComeAndGoReleaseOnlyTheirOwnResources()
    {
        var shared = new Material { Name = "shared", BaseColorTexture = new TextureReference { Texture = Png("shared") } };
        var scene = new Scene();
        var kept = scene.Add(TestScenes.Ball("kept", Vector3.Zero, shared));
        var resources = new GpuResources(scene);
        var builder = new FrameBuilder(scene, resources);
        Frame(builder);
        var (mesh, material) = (resources.MeshId(kept.Mesh!.Primitives[0]), resources.MaterialId(shared));
        for (var step = 0; step < 40; step++)
        {
            var own = new Material { Name = "own", BaseColorTexture = new TextureReference { Texture = Png("own") } };
            var (first, second) = (scene.Add(TestScenes.Ball("first", new(3, 0, 0), own)), scene.Add(TestScenes.Ball("second", new(-3, 0, 0), shared)));
            Assert.Equal(3, Frame(builder).Header(1));
            Assert.Empty(resources.PendingMeshReleases);
            int[] meshes = [resources.MeshId(first.Mesh!.Primitives[0]), resources.MeshId(second.Mesh!.Primitives[0])];
            var painted = resources.MaterialId(own);

            scene.Nodes.Remove(first);
            scene.Nodes.Remove(second);
            Assert.Equal(1, Frame(builder).Header(1));
            Assert.Equal(meshes.Order(), resources.PendingMeshReleases.Order());
            Assert.Equal([painted], resources.PendingMaterialReleases);
            Assert.Equal([step + 1], resources.PendingTextureReleases);
            resources.PendingMeshReleases.Clear();
            resources.PendingMaterialReleases.Clear();
            resources.PendingTextureReleases.Clear();
        }
        Assert.Equal(mesh, resources.MeshId(kept.Mesh.Primitives[0]));
        Assert.Equal(material, resources.MaterialId(shared));
        Assert.False(resources.IsMeshReleased(mesh) || resources.IsMaterialReleased(material) || resources.IsTextureReleased(0));
    }
}
