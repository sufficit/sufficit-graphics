using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

/// <summary>
/// The part table caches what only changes with the structure, and object entries of parts that did not move are not
/// rebuilt. These are the cases where skipping would be wrong.
/// </summary>
public class WebGpuPartTableTests
{
    private static readonly OrbitCamera Camera = new() { Target = Vector3.Zero, Radius = 30, Beta = .6f, Far = 500 };

    private static PacketReader Frame(FrameBuilder builder) => new(builder.Build(Camera, 1, new SceneLighting()));

    private static (Scene Scene, Node Parent, Node Child, Material Leaves) Plant()
    {
        var scene = new Scene();
        var leaves = new Material { Name = "leaves" };
        var parent = scene.Add(new Node("plant") { Mesh = MeshBuilder.ToMesh("stem", MeshBuilder.Box(new(.2f, 2, .2f))) });
        var child = parent.AddChild(new Node("crown") { Translation = new(0, 2, 0), Mesh = MeshBuilder.ToMesh("crown", MeshBuilder.Sphere(1, 12, 6, leaves)) });
        return (scene, parent, child, leaves);
    }

    [Fact]
    public void AParentMoveResendsItsChildren()
    {
        var (scene, parent, _, _) = Plant();
        var builder = new FrameBuilder(scene, new GpuResources(scene));
        Assert.Equal(2, Frame(builder).Header(2));
        Assert.Equal(0, Frame(builder).Header(2));
        parent.Translation += Vector3.UnitX;
        Assert.Equal(2, Frame(builder).Header(2));            // the parent and the child it carries
        Assert.Equal(0, Frame(builder).Header(2));
    }

    [Fact]
    public void AWindChangeIsSentEvenWhenNothingMoves()
    {
        var (scene, _, child, leaves) = Plant();
        var builder = new FrameBuilder(scene, new GpuResources(scene));
        Frame(builder);
        Frame(builder);
        leaves.WindResponse = 1;
        var p = Frame(builder);
        Assert.True(p.Header(2) >= 1);
        Assert.True(p.Updated.Count >= 1);
        Assert.Equal(0, Frame(builder).Header(2));
    }

    [Fact]
    public void AHiddenNodeComesBackWithItsEntryAndAFullFrameResendsEverything()
    {
        var (scene, _, child, _) = Plant();
        var builder = new FrameBuilder(scene, new GpuResources(scene));
        Frame(builder);
        child.Visible = false;
        Assert.Equal(1, Frame(builder).Header(1));
        child.Visible = true;
        var p = Frame(builder);
        Assert.Equal(2, p.Header(1));
        Assert.Equal(0, p.Header(2));                          // the executor still holds its entry
        var full = new PacketReader(builder.Build(Camera, 1, new SceneLighting(), full: true));
        Assert.Equal(2, full.Header(2));
    }

    [Fact]
    public void KeptPosesMatchAFrameBuiltFromScratch()
    {
        var (scene, parent, child, _) = Plant();
        var tip = child.AddChild(new Node("tip") { Translation = new(0, 1, 0), Mesh = MeshBuilder.ToMesh("tip", MeshBuilder.Box(new(.1f, .5f, .1f))) });
        var builder = new FrameBuilder(scene, new GpuResources(scene));
        Frame(builder);
        Frame(builder);                                        // every pose is now a kept one
        Action[] edits =
        [
            () => { },
            () => parent.Translation += Vector3.UnitX,         // carries two levels of children
            () => child.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, .5f),
            () => tip.Scale = new(2, 1, 1),
            () => child.Visible = false,
            () => parent.Translation += Vector3.UnitZ,         // moves while the children are hidden
            () => child.Visible = true,
        ];
        for (var step = 0; step < edits.Length; step++)
        {
            edits[step]();
            var kept = new PacketReader(builder.Build(Camera, 1, new SceneLighting(), full: true));
            var fresh = new PacketReader(new FrameBuilder(scene, new GpuResources(scene)).Build(Camera, 1, new SceneLighting(), full: true));
            Assert.Equal(fresh.Updated.Keys.Order(), kept.Updated.Keys.Order());
            // Only what is drawn: a hidden part keeps its old entry here, and a fresh builder never writes one.
            var drawn = fresh.Instances.Select(slot => (int)slot).Distinct().Order().ToArray();
            Assert.Equal(drawn, kept.Instances.Select(slot => (int)slot).Distinct().Order());
            Assert.NotEmpty(drawn);
            foreach (var slot in drawn)
                Assert.True(fresh.Entry(slot).SequenceEqual(kept.Entry(slot)), $"step {step}, slot {slot}");
        }
    }

    [Fact]
    public void NodesThatComeAndGoLeaveTheOtherPartsAsAFrameBuiltFromScratch()
    {
        var (scene, _, _, leaves) = Plant();
        Node Tile(string name, float x) => new(name) { Translation = new(x, 0, 0), Mesh = MeshBuilder.ToMesh(name, MeshBuilder.Box(new(1, .2f, 1), leaves)) };
        var (first, middle) = (Tile("first", -3), Tile("middle", 3));
        var copies = new Node("copies") { Mesh = MeshBuilder.ToMesh("copies", MeshBuilder.Box(new(.3f, .3f, .3f))), Instances = new NodeInstances(3) };
        scene.Nodes.Add(middle);
        scene.Nodes.Add(copies);
        var builder = new FrameBuilder(scene, new GpuResources(scene));
        Frame(builder);
        Action[] edits =
        [
            () => scene.Nodes.Insert(0, first),                // every other node changes its place
            () => scene.Nodes.Remove(middle),
            () => scene.Nodes.Add(middle),
            () => { scene.Nodes.Remove(first); scene.Nodes.Insert(1, Tile("other", 5)); },
            () => copies.Visible = false,
            () => { scene.Nodes.Insert(0, first); copies.Visible = true; },
        ];
        for (var step = 0; step < edits.Length; step++)
        {
            edits[step]();
            var kept = new PacketReader(builder.Build(Camera, 1, new SceneLighting(), full: true));
            var fresh = new PacketReader(new FrameBuilder(scene, new GpuResources(scene)).Build(Camera, 1, new SceneLighting(), full: true));
            // Slots and resource ids depend on history; what is drawn does not.
            Assert.Equal(Entries(fresh), Entries(kept));
            Assert.NotEmpty(Entries(kept));
            Assert.Equal(0, Frame(builder).Header(2));         // nothing is left to send once the change went out
        }

        static string[] Entries(PacketReader packet) =>
            [.. packet.Instances.Distinct().Select(slot => string.Join(' ', packet.Entry((int)slot).ToArray())).Order(StringComparer.Ordinal)];
    }

    [Fact]
    public void BatchesNeedNoSortingAndStayDeterministic()
    {
        var scene = TestScenes.Forest(50);
        var a = new FrameBuilder(scene, new GpuResources(scene));
        var b = new FrameBuilder(scene, new GpuResources(scene));
        var first = Frame(a);
        Assert.Equal(first.Words, Frame(b).Words);             // same scene, same packet
        Assert.Equal(2, first.Header(1));                      // trunks and crowns, one instanced draw each
    }
}
