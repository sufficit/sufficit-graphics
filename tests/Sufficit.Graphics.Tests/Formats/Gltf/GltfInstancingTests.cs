using System.Numerics;
using Sufficit.Graphics.Formats.Gltf;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.Tests;

// C20 V1: EXT_mesh_gpu_instancing in the reader and the writer.
public class GltfInstancingTests
{
    [Fact]
    public void InstancesRoundTripThroughGlb()
    {
        var scene = InstancedScenes.Instances(20);
        var grove = scene.Nodes[0];
        grove.Light = new Light { Kind = LightKind.Point, Intensity = 5 };   // both node extensions in one object
        var glb = GltfWriter.ToGlb(scene);
        Assert.Contains(GltfExtensions.MeshGpuInstancing, System.Text.Encoding.UTF8.GetString(glb));
        var node = GltfReader.Read(glb).Nodes.Single();
        Assert.NotNull(node.Light);
        var instances = node.Instances!;
        Assert.Equal(20, instances.Count);
        for (var i = 0; i < 20; i++)
        {
            var (t, r, s) = InstancedScenes.Placement(i, 20);
            Assert.Equal(t, instances.Translation(i));
            Assert.True(Quaternion.Dot(r, instances.Rotation(i)) > .99999f);
            Assert.Equal(s, instances.Scale(i));
        }
    }

    [Fact]
    public void DefaultComponentsAreLeftOutAndIdentitySetsStillWriteOneAttribute()
    {
        var scene = new Scene();
        scene.Add(new Node { Mesh = MeshBuilder.ToMesh("box", MeshBuilder.Box(Vector3.One)), Instances = new NodeInstances(3) });
        var json = System.Text.Encoding.UTF8.GetString(GltfWriter.ToGlb(scene));
        Assert.Contains("\"TRANSLATION\"", json);
        Assert.DoesNotContain("\"ROTATION\"", json);
        Assert.DoesNotContain("\"SCALE\"", json);
        Assert.Equal(3, GltfReader.Read(GltfWriter.ToGlb(scene)).Nodes.Single().Instances!.Count);
        // A node without a mesh has nothing to instance: the extension is not written.
        var empty = new Scene();
        empty.Add(new Node { Instances = new NodeInstances(2) });
        Assert.DoesNotContain(GltfExtensions.MeshGpuInstancing, System.Text.Encoding.UTF8.GetString(GltfWriter.ToGlb(empty)));
    }

    [Fact]
    public void MismatchedAttributeCountsAreRejected() =>
        Assert.Throws<ArgumentException>(() => new NodeInstances([Vector3.Zero, Vector3.One], [Quaternion.Identity], []));

    [SkippableFact]
    [Trait(TestCategory.Name, TestCategory.Samples)]
    public void SimpleInstancingHas125Cubes()
    {
        var scene = GltfReader.Load(SampleAssets.Require("khronos", "SimpleInstancing", "glTF-Binary", "SimpleInstancing.glb"));
        var instances = scene.Nodes.Single().Instances!;
        Assert.Equal(125, instances.Count);
        // The first cube is untransformed; the last sits at (10, 10, 10), scaled by 2.
        Assert.Equal(Vector3.Zero, instances.Translation(0));
        Assert.Equal(Vector3.One, instances.Scale(0));
        Assert.True(Vector3.Distance(new Vector3(10), instances.Translation(124)) < 1e-4f);
        Assert.True(Vector3.Distance(new Vector3(2), instances.Scale(124)) < 1e-4f);
        Assert.Equal(125 * 12, scene.CountTriangles());
        var again = GltfReader.Read(GltfWriter.ToGlb(scene)).Nodes.Single().Instances!;
        Assert.Equal(125, again.Count);
        Assert.Equal(instances.Matrix(77), again.Matrix(77));
    }
}
