using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.Tests;

/// <summary>The any-hit segment test behind annotation occlusion.</summary>
public class SceneOcclusionTests
{
    private static Scene Wall(Material? material = null, PrimitiveTopology topology = PrimitiveTopology.Triangles)
    {
        // A 2 x 2 square in the plane z = 0, facing +Z.
        var primitive = new MeshPrimitive
        {
            Positions = [new(-1, -1, 0), new(1, -1, 0), new(-1, 1, 0), new(1, 1, 0)],
            Indices = topology == PrimitiveTopology.Triangles ? [0, 1, 2, 2, 1, 3] : [0, 1, 2, 3],
            Topology = topology,
            Material = material
        };
        var scene = new Scene();
        scene.Add(new Node("wall") { Mesh = MeshBuilder.ToMesh("wall", primitive) });
        return scene;
    }

    [Theory]
    [InlineData(PrimitiveTopology.Triangles)]
    [InlineData(PrimitiveTopology.TriangleStrip)]
    public void ASurfaceBetweenTheEndsOccludes(PrimitiveTopology topology)
    {
        var scene = Wall(topology: topology);
        Assert.True(scene.IsOccluded(new(0, 0, 3), new(0, 0, -3)));
        Assert.True(scene.IsOccluded(new(.9f, .9f, 3), new(.9f, .9f, -3)));
        Assert.False(scene.IsOccluded(new(1.5f, 0, 3), new(1.5f, 0, -3)));
        // The segment ends before the wall, or the margin covers the wall the anchor sits on.
        Assert.False(scene.IsOccluded(new(0, 0, 3), new(0, 0, .1f)));
        Assert.False(scene.IsOccluded(new(0, 0, 3), new(0, 0, 0), margin: .01f));
    }

    [Fact]
    public void BackFacesBlendedMaterialsAndHiddenNodesDoNotOcclude()
    {
        Assert.False(Wall().IsOccluded(new(0, 0, -3), new(0, 0, 3)));
        Assert.True(Wall(new Material { DoubleSided = true }).IsOccluded(new(0, 0, -3), new(0, 0, 3)));
        Assert.False(Wall(new Material { AlphaMode = AlphaMode.Blend }).IsOccluded(new(0, 0, 3), new(0, 0, -3)));
        Assert.False(Wall(new Material { TransmissionFactor = 1 }).IsOccluded(new(0, 0, 3), new(0, 0, -3)));
        var hidden = Wall();
        hidden.Nodes[0].Visible = false;
        Assert.False(hidden.IsOccluded(new(0, 0, 3), new(0, 0, -3)));
    }

    [Fact]
    public void NodeTransformsAndCachedBoundsAreUsed()
    {
        var scene = Wall();
        var parent = new Node("parent") { Translation = new(5, 0, 0) };
        var wall = scene.Nodes[0];
        scene.Nodes.Clear();
        parent.AddChild(wall);
        scene.Add(parent);
        Assert.False(scene.IsOccluded(new(0, 0, 3), new(0, 0, -3)));
        Assert.True(scene.IsOccluded(new(5, 0, 3), new(5, 0, -3)));
        // Bounds come from the cache when one is given: empty bounds reject the primitive.
        Assert.False(scene.IsOccluded(new(5, 0, 3), new(5, 0, -3), bounds: _ => BoundingBox.Empty));
        Assert.False(scene.IsOccluded(Vector3.Zero, Vector3.Zero));
    }
}
