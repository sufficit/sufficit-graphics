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
    public void KeptOrdersMatchATableSortedFromScratch()
    {
        var scene = new Scene();
        Material[] materials = [new() { Name = "a" }, new() { Name = "b" }, new() { Name = "c", AlphaMode = AlphaMode.Mask }];
        Node Tile(int i) => new($"tile{i}") { Mesh = MeshBuilder.ToMesh($"tile{i}", MeshBuilder.Box(new(1, 1, 1), materials[i % 3])) };
        var tiles = Enumerable.Range(0, 12).Select(Tile).ToArray();
        scene.Nodes.AddRange(tiles);
        var (resources, slots, table) = (new GpuResources(scene), new ObjectSlots(), new PartTable());
        var frames = new FrameScene(scene, scene);
        Action[] edits =
        [
            () => { },
            () => scene.Nodes.Remove(tiles[4]),
            () => scene.Nodes.Insert(0, Tile(20)),
            () => { scene.Nodes.RemoveAt(2); scene.Nodes.Add(Tile(21)); scene.Nodes.Add(tiles[4]); },
            () => scene.Nodes.Reverse(),                       // kept parts change places among themselves
            () => materials[0].AlphaMode = AlphaMode.Blend,    // casters leave the shadow order
            () => materials[0].AlphaMode = AlphaMode.Opaque,   // and come back
            () => scene.Nodes.Clear(),
            () => scene.Nodes.AddRange(tiles),
        ];
        for (var step = 0; step < edits.Length; step++)
        {
            edits[step]();
            frames.Refresh(out _);
            resources.RefreshMaterials();
            foreach (var node in frames.MeshNodes)
                foreach (var primitive in node.Mesh!.Primitives) resources.Include(node, primitive);
            table.Rebuild(frames, resources, slots);
            var fresh = new PartTable();
            fresh.Rebuild(frames, resources, slots);
            Assert.Equal(scene.Nodes.Count, table.Parts.Length);
            Assert.True(Names(fresh.Parts).SequenceEqual(Names(table.Parts)), $"step {step}: batches");
            Assert.True(Names(fresh.ShadowOrder).SequenceEqual(Names(table.ShadowOrder)), $"step {step}: shadows");
        }

        static IEnumerable<string?> Names(DrawItem[] parts) => parts.Select(static part => part.Node.Name);
    }

    [Fact]
    public void KeptBindingsMatchATableLookedUpFromScratch()
    {
        var (scene, parent, child, leaves) = Plant();
        var (stem, other) = (parent.Mesh!.Primitives[0], new Material { Name = "other", DoubleSided = true });
        var copies = scene.Add(new Node("copies") { Mesh = MeshBuilder.ToMesh("copies", MeshBuilder.Box(new(.3f, .3f, .3f), leaves)), Instances = new NodeInstances(3) });
        var proxy = MeshBuilder.ToMesh("proxy", MeshBuilder.Box(new(1, 1, 1)));
        var (resources, slots, table) = (new GpuResources(scene), new ObjectSlots(), new PartTable());
        var frames = new FrameScene(scene, scene);
        Action[] edits =
        [
            () => { },
            () => scene.Add(new Node("extra") { Mesh = MeshBuilder.ToMesh("extra", MeshBuilder.Box(new(1, 1, 1), other)) }),
            () => stem.Material = other,
            () => stem.Material = null,
            () => leaves.WindResponse = 1,                     // the stem sways with its crown
            () => leaves.WindResponse = 0,
            () => leaves.AlphaMode = AlphaMode.Mask,
            () => leaves.AlphaMode = AlphaMode.Opaque,
            () => parent.ShadowMesh = proxy,
            () => proxy.Primitives.Clear(),
            () => parent.ShadowMesh = null,
            () => copies.Instances = new NodeInstances(5),
            () => scene.Nodes.Remove(parent),
            () => scene.Nodes.Insert(0, parent),               // the same primitives under new mesh ids
            () => parent.RemoveChild(child),
        ];
        for (var step = 0; step < edits.Length; step++)
        {
            edits[step]();
            frames.Refresh(out _);
            resources.RefreshMaterials();
            resources.FindSwaying(frames.MeshNodes);
            foreach (var node in frames.MeshNodes)
            {
                foreach (var primitive in node.Mesh!.Primitives) resources.Include(node, primitive);
                resources.IncludeShadowMesh(node);
            }
            resources.Collect(frames.MeshNodes);
            table.Forget(resources.ReleasedPrimitives);
            var before = table.Parts.ToDictionary(static part => part, static part => part.Binding);
            table.Rebuild(frames, resources, slots);
            var fresh = new PartTable();
            fresh.Rebuild(frames, resources, slots);
            Assert.NotEmpty(table.Parts);
            Assert.True(Bound(fresh.Parts).SequenceEqual(Bound(table.Parts)), $"step {step}: parts");
            Assert.True(Bound(fresh.ShadowOrder).SequenceEqual(Bound(table.ShadowOrder)), $"step {step}: shadows");
            // A node that only joins the scene leaves every other binding alone.
            if (step == 1) Assert.All(before, static kept => Assert.Same(kept.Value, kept.Key.Binding));
        }

        static IEnumerable<object> Bound(DrawItem[] parts) => parts.Select(static part => (object)(part.Slot, part.NodeIndex, part.Pipeline, part.Mesh,
            part.Material, (part.Blend, part.Solid, part.Casts), part.ShadowMesh, part.ShadowKey, part.MorphOffset, part.LocalBounds.Min, part.LocalBounds.Max));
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
