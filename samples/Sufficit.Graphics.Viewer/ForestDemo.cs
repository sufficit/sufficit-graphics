using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.Viewer;

/// <summary>Many nodes sharing two meshes: exercises culling and instanced draws.</summary>
public static class ForestDemo
{
    public static Scene Create(int count)
    {
        var scene = new Scene { Name = $"forest-{count}" };
        var bark = new Material { Name = "bark", BaseColorFactor = new(.36f, .25f, .16f, 1), MetallicFactor = 0, RoughnessFactor = .9f, WindResponse = .2f };
        var leaves = new Material { Name = "leaves", BaseColorFactor = new(.18f, .45f, .16f, 1), MetallicFactor = 0, RoughnessFactor = .8f, WindResponse = 1, Porosity = .8f };
        var trunk = MeshBuilder.ToMesh("trunk", MeshBuilder.Capsule(.2f, 2, material: bark));
        var crown = MeshBuilder.ToMesh("crown", MeshBuilder.Sphere(1, 16, 8, leaves));
        var side = (int)Math.Ceiling(Math.Sqrt(count));
        var random = new Random(11);
        for (var i = 0; i < count; i++)
        {
            var tree = scene.Add(new Node($"tree{i}")
            {
                Translation = new((i % side - side / 2) * 4 + random.NextSingle(), 0, (i / side - side / 2) * 4 + random.NextSingle()),
                Scale = new(.8f + random.NextSingle() * .5f),
                Mesh = trunk
            });
            tree.AddChild(new Node("crown") { Translation = new(0, 2.5f, 0), Mesh = crown });
        }
        return scene;
    }
}
