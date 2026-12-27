using System.Numerics;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

/// <summary>The wind of the plants is kept between frames: when it may be kept, and when keeping it would be wrong.</summary>
public class PlantWindTests
{
    private static readonly OrbitCamera Camera = new() { Target = Vector3.Zero, Radius = 30, Beta = .6f, Far = 500 };

    private static DrawItem Part(Node root, Material material, float bottom, float top) =>
        new(root, 0, root, MeshBuilder.ToMesh("part", MeshBuilder.Box(Vector3.One, material)).Primitives[0], 0)
        {
            Bounds = new BoundingBox(new(0, bottom, 0), new(1, top, 1)),
        };

    [Fact]
    public void PlantsAreFoundAgainOnlyWhenAWindyPartChanges()
    {
        var (plant, walker) = (new Node("plant"), new Node("walker"));
        var (bark, leaves) = (new Material { Name = "bark" }, new Material { Name = "leaves", WindResponse = .5f });
        var trunk = Part(plant, bark, 0, 2);
        var crown = Part(plant, leaves, 1, 4);
        var body = Part(walker, bark, 0, 1);
        var wind = new PlantWind();
        wind.Assign([trunk, crown, body]);
        var version = wind.Version;
        Assert.Equal(new Vector4(.5f, 1, 3, 0), trunk.Wind);
        Assert.Equal(new Vector4(.5f, 1, 3, .5f), crown.Wind);
        Assert.Equal(default, body.Wind);

        body.Bounds = new BoundingBox(new(5, 0, 0), new(6, 1, 1));
        wind.Assign([trunk, crown, body]);
        wind.Assign([crown]);
        wind.Assign([trunk, crown, body]);
        Assert.Equal(version, wind.Version);                   // nothing that bends changed

        crown.Bounds = new BoundingBox(new(0, 1, 0), new(1, 6, 1));
        wind.Assign([trunk, crown, body]);
        Assert.Equal(5, trunk.Wind.Z);
        leaves.WindResponse = 1;
        wind.Assign([trunk, crown, body]);
        Assert.Equal(new Vector4(1, 1, 5, 0), trunk.Wind);
        wind.Assign([trunk, body]);                            // the crown is hidden: the trunk stands still
        Assert.Equal(default, trunk.Wind);
        wind.Assign([trunk, crown, body]);
        Assert.Equal(new Vector4(1, 1, 5, 0), trunk.Wind);
        leaves.WindResponse = 0;
        wind.Assign([trunk, crown, body]);
        Assert.Equal(default, trunk.Wind);
        Assert.Equal(default, crown.Wind);
    }

    [Fact]
    public void KeptWindMatchesAFrameBuiltFromScratch()
    {
        var scene = new Scene();
        var leaves = new Material { Name = "leaves", WindResponse = .5f };
        // The rock comes first: the branch added later is then last in scene order, so both builders give it the same slot.
        var rock = scene.Add(new Node("rock") { Translation = new(4, 0, 0), Mesh = MeshBuilder.ToMesh("rock", MeshBuilder.Box(Vector3.One)) });
        var plant = scene.Add(new Node("plant") { Mesh = MeshBuilder.ToMesh("stem", MeshBuilder.Box(new(.2f, 2, .2f))) });
        var crown = plant.AddChild(new Node("crown") { Translation = new(0, 2, 0), Mesh = MeshBuilder.ToMesh("crown", MeshBuilder.Sphere(1, 12, 6, leaves)) });
        var builder = new FrameBuilder(scene, new GpuResources(scene));
        Action[] edits =
        [
            () => { },
            () => { },
            () => rock.Translation += Vector3.UnitX,
            () => crown.Translation += Vector3.UnitY,
            () => leaves.WindResponse = 1,
            () => plant.Translation += Vector3.UnitY,
            () => crown.Visible = false,
            () => crown.Visible = true,
            () => plant.AddChild(new Node("branch") { Translation = new(0, 4, 0), Mesh = MeshBuilder.ToMesh("branch", MeshBuilder.Sphere(1, 12, 6, leaves)) }),
            () => leaves.WindResponse = 0,
        ];
        for (var step = 0; step < edits.Length; step++)
        {
            edits[step]();
            var kept = new PacketReader(builder.Build(Camera, 1, new SceneLighting(), full: true));
            var fresh = new PacketReader(new FrameBuilder(scene, new GpuResources(scene)).Build(Camera, 1, new SceneLighting(), full: true));
            var drawn = fresh.Instances.Select(slot => (int)slot).Distinct().Order().ToArray();
            Assert.NotEmpty(drawn);
            foreach (var slot in drawn)
                Assert.True(fresh.Entry(slot).SequenceEqual(kept.Entry(slot)), $"step {step}, slot {slot}");
        }
    }
}
