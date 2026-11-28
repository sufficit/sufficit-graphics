using System.Numerics;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Effects;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.Viewer;

/// <summary>A pool surrounded by banks and trees: water waves, mirror reflection, refraction, foam, wind and rain.</summary>
public static class LakeDemo
{
    public static Scene Create(bool calm)
    {
        var scene = new Scene { Name = "lake" };
        Material Paint(string name, Vector3 color, float metallic = 0, float roughness = .8f) =>
            new() { Name = name, BaseColorFactor = new Vector4(color, 1), MetallicFactor = metallic, RoughnessFactor = roughness };
        var sand = Paint("sand", new(.55f, .47f, .33f));
        var grass = Paint("grass", new(.22f, .38f, .14f));
        var stone = Paint("stone", new(.72f, .16f, .12f), roughness: .6f);
        var gold = Paint("gold", new(1f, .78f, .34f), metallic: 1, roughness: .2f);

        scene.Add(new Node("seabed") { Translation = new(0, -1.4f, 0), Mesh = MeshBuilder.ToMesh("seabed", MeshBuilder.Plane(40, 40, sand)) });
        // Banks around a 24 x 24 pool.
        foreach (var (position, size) in new[]
                 {
                     (new Vector3(0, -.5f, -16), new Vector3(40, 2, 8)), (new Vector3(0, -.5f, 16), new Vector3(40, 2, 8)),
                     (new Vector3(-16, -.5f, 0), new Vector3(8, 2, 24)), (new Vector3(16, -.5f, 0), new Vector3(8, 2, 24)),
                 })
            scene.Add(new Node("bank") { Translation = position, Mesh = MeshBuilder.ToMesh("bank", MeshBuilder.Box(size, grass)) });
        scene.Add(new Node("pillar") { Translation = new(3, .6f, -3), Mesh = MeshBuilder.ToMesh("pillar", MeshBuilder.Box(new(1, 4, 1), stone)) });
        scene.Add(new Node("sphere") { Translation = new(-4, .1f, 2), Mesh = MeshBuilder.ToMesh("sphere", MeshBuilder.Sphere(1.3f, 48, 24, gold)) });

        var trees = ForestDemo.Create(16);
        var spots = new[] { new Vector3(-14, .5f, -13), new Vector3(-9, .5f, -14), new Vector3(-3, .5f, -14), new Vector3(4, .5f, -13),
            new Vector3(10, .5f, -14), new Vector3(14, .5f, -12), new Vector3(-14, .5f, -6), new Vector3(14, .5f, -5) };
        for (var i = 0; i < spots.Length; i++)
        {
            var tree = trees.Nodes[i];
            trees.Nodes[i] = new Node("unused");
            tree.Translation = spots[i];
            scene.Add(tree);
        }

        var water = calm ? WaterSurface.Calm(Vector3.Zero, new Vector2(24, 24)) : new WaterSurface { Center = Vector3.Zero, Size = new(24, 24) };
        water.Name = "lake";
        scene.Water.Add(water);
        scene.Weather.Wind.Speed = calm ? 1 : 5;
        return scene;
    }
}
