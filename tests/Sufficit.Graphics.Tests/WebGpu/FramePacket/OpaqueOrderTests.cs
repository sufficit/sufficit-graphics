using System.Numerics;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

/// <summary>Opaque draws go from the nearest to the farthest, with the draws of one pipeline together.</summary>
public class OpaqueOrderTests
{
    [Fact]
    public void OpaqueDrawsGoFromTheNearestToTheFarthestAndTheDomeComesLast()
    {
        var scene = new Scene();
        // The dome comes first in the scene, so its pipeline has the lowest id.
        var sky = new Material { Unlit = true, DoubleSided = true };
        var dome = scene.Add(new Node("dome") { Mesh = MeshBuilder.ToMesh("dome", MeshBuilder.Sphere(150, 24, 16, sky)) });
        Node Box(string name, float z) => scene.Add(new Node(name)
        {
            Translation = new(0, 0, z), Mesh = MeshBuilder.ToMesh(name, MeshBuilder.Box(Vector3.One, new Material { Name = name })),
        });
        var far = Box("far", -20);
        var near = Box("near", 4);
        var middle = Box("middle", -5);
        var resources = new GpuResources(scene);
        var builder = new FrameBuilder(scene, resources);
        uint[] Meshes(params Node[] nodes) => [.. nodes.Select(n => (uint)resources.MeshId(n.Mesh!.Primitives[0]))];
        uint[] Drawn(float alpha) => new PacketReader(builder.Build(
            new OrbitCamera { Radius = 30, Alpha = alpha, Beta = MathF.PI / 2, Far = 500 }, 1.5f, new SceneLighting())).Draws(1);

        Assert.Equal(Meshes(near, middle, far, dome), Drawn(MathF.PI / 2));   // seen from +Z
        Assert.Equal(Meshes(far, middle, near, dome), Drawn(-MathF.PI / 2));  // seen from -Z
    }
}
