using System.Numerics;
using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.WebGpu;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

// C20 V1: a node's instances (EXT_mesh_gpu_instancing) become parts of the existing batching, with no node per instance.
public class WebGpuInstancingTests(ITestOutputHelper output)
{
    private static readonly OrbitCamera Camera = new() { Target = new(0, 1, 0), Radius = 25, Beta = 1.2f, Far = 500 };
    private static readonly SceneLighting Lighting = new() { Environment = null };

    // Object entries of the visible slots, keyed by their model matrix (slot numbers differ between the two scenes).
    private static string[] Entries(PacketReader p) => [.. p.Updated.Values
        .Select(o => string.Join(",", Enumerable.Range(0, 16).Select(i => MathF.Round(p.Words[o + i], 4).ToString(System.Globalization.CultureInfo.InvariantCulture))))
        .Order(StringComparer.Ordinal)];

    [Fact]
    public void InstancesDrawLikeOneNodePerInstance()
    {
        var nodes = InstancedScenes.Nodes(50);
        var instanced = InstancedScenes.Instances(50);
        var a = new PacketReader(new FrameBuilder(nodes, new GpuResources(nodes)).Build(Camera, 1.5f, Lighting));
        var b = new PacketReader(new FrameBuilder(instanced, new GpuResources(instanced)).Build(Camera, 1.5f, Lighting));
        Assert.Equal(2, b.Header(1));                    // trunks and crowns, one instanced draw each
        Assert.Equal(a.Header(1), b.Header(1));
        Assert.Equal(a.Header(7), b.Header(7));          // the same instances drawn after culling
        Assert.Equal(a.Header(5), b.Header(5));          // and the same shadow draws
        Assert.Equal(100, b.Header(2));                  // one object per instance and primitive
        Assert.Equal(Entries(a), Entries(b));            // with the same model matrices
    }

    [Fact]
    public void MovingOneInstanceResendsOnlyItsObjects()
    {
        var scene = InstancedScenes.Instances(50);
        var frame = new FrameBuilder(scene, new GpuResources(scene));
        frame.Build(Camera, 1.5f, Lighting);
        Assert.Equal(0, new PacketReader(frame.Build(Camera, 1.5f, Lighting)).Header(2));
        var instances = scene.Nodes[0].Instances!;
        instances.Set(7, instances.Translation(7) + Vector3.UnitY, instances.Rotation(7), instances.Scale(7));
        Assert.Equal(2, new PacketReader(frame.Build(Camera, 1.5f, Lighting)).Header(2));   // its trunk and crown
        Assert.Equal(0, new PacketReader(frame.Build(Camera, 1.5f, Lighting)).Header(2));
        // Moving the node moves every instance.
        scene.Nodes[0].Translation = new Vector3(0, .5f, 0);
        Assert.Equal(100, new PacketReader(frame.Build(Camera, 1.5f, Lighting)).Header(2));
    }

    [Fact]
    public void ReplacingOrHidingTheInstancesRebuildsTheParts()
    {
        var scene = InstancedScenes.Instances(50);
        var node = scene.Nodes[0];
        var frame = new FrameBuilder(scene, new GpuResources(scene));
        frame.Build(Camera, 1.5f, Lighting);
        node.Instances = new NodeInstances(3);           // three trees at the origin
        Assert.Equal(6, new PacketReader(frame.Build(Camera, 1.5f, Lighting)).Header(7));
        node.Instances = new NodeInstances(0);           // no instances: nothing is drawn
        Assert.Equal(0, new PacketReader(frame.Build(Camera, 1.5f, Lighting)).Header(1));
        node.Instances = null;                           // the node itself again
        Assert.Equal(2, new PacketReader(frame.Build(Camera, 1.5f, Lighting)).Header(7));
        // A hidden node that moves while hidden shows its new pose when it comes back.
        node.Instances = new NodeInstances(2);
        frame.Build(Camera, 1.5f, Lighting);
        node.Visible = false;
        frame.Build(Camera, 1.5f, Lighting);
        node.Instances.Set(1, new Vector3(3, 0, 0), Quaternion.Identity, Vector3.One);
        frame.Build(Camera, 1.5f, Lighting);
        node.Visible = true;
        var p = new PacketReader(frame.Build(Camera, 1.5f, Lighting));
        Assert.Contains(p.Updated.Values, o => p.Words[o + 12] == 3);
    }

    [Fact]
    public void SteadyInstancedFramesAllocateNothing()
    {
        var bytes = FrameAllocationTests.BytesPerFrame(InstancedScenes.Instances(2000), Camera, Lighting);
        output.WriteLine($"2000 instances: {bytes} bytes allocated per frame");
        Assert.InRange(bytes, 0, 4096);
    }

    [Fact]
    public void PicksAnnotationsAndOcclusionSeeEachInstance()
    {
        var scene = InstancedScenes.Instances(9);
        var node = scene.Nodes[0];
        var (t, _, _) = InstancedScenes.Placement(4, 9);
        var hit = scene.Raycast(new Ray(new Vector3(t.X, 20, t.Z), -Vector3.UnitY));
        Assert.NotNull(hit);
        Assert.Same(node, hit.Node);
        Assert.Equal(4, hit.Instance);
        var annotation = Annotation.FromHit("crown", hit);
        Assert.Equal(4, annotation.Instance);
        Assert.True(Vector3.Distance(hit.Point, annotation.WorldPosition) < 1e-4f);
        // The annotation follows its instance.
        node.Instances!.Set(4, t + new Vector3(0, 1, 0), node.Instances.Rotation(4), node.Instances.Scale(4));
        Assert.True(Vector3.Distance(hit.Point + Vector3.UnitY, annotation.WorldPosition) < 1e-3f);
        // Seen from below, the instance's own trunk and crown hide the anchor.
        Assert.True(scene.IsOccluded(new Vector3(t.X, -5, t.Z), annotation.WorldPosition, .01f));
        Assert.False(scene.IsOccluded(new Vector3(t.X, 30, 30), new Vector3(t.X, 30, -30)));
        Assert.Equal(9 * scene.Nodes[0].Mesh!.Primitives.Sum(p => p.GetTriangleIndices().Length / 3), scene.CountTriangles());
        var bounds = scene.ComputeBounds();
        Assert.True(bounds.Max.X > 3 && bounds.Min.X < -3);
    }
}
