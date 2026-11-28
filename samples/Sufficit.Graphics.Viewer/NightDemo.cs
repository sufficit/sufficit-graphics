using System.Numerics;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.Viewer;

/// <summary>Night park in fog: street lamps (spot lights with shadows), a lantern (point light) and trees in the wind.</summary>
public static class NightDemo
{
    public static Scene Create()
    {
        var scene = new Scene { Name = "night" };
        var asphalt = new Material { Name = "ground", BaseColorFactor = new(.18f, .18f, .19f, 1), MetallicFactor = 0, RoughnessFactor = .85f, Porosity = .7f };
        var metal = new Material { Name = "pole", BaseColorFactor = new(.1f, .1f, .11f, 1), MetallicFactor = .9f, RoughnessFactor = .4f, Porosity = 0 };
        var glow = new Material { Name = "bulb", BaseColorFactor = new(1, .9f, .7f, 1), EmissiveFactor = new(1, .85f, .6f), EmissiveStrength = 20, Unlit = true };
        scene.Add(new Node("ground") { Mesh = MeshBuilder.ToMesh("ground", MeshBuilder.Plane(50, 50, asphalt)) });

        var forest = ForestDemo.Create(25);
        foreach (var tree in forest.Nodes.ToList())
        {
            tree.Translation = tree.Translation * 1.6f + new Vector3(0, 0, -4);
            scene.Add(tree);
        }

        foreach (var x in new[] { -6f, 6f })
        {
            var pole = scene.Add(new Node("pole") { Translation = new(x, 0, 4), Mesh = MeshBuilder.ToMesh("pole", MeshBuilder.Capsule(.08f, 5.2f, material: metal)) });
            pole.AddChild(new Node("arm") { Translation = new(0, 5.05f, 0), Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2), Mesh = MeshBuilder.ToMesh("arm", MeshBuilder.Capsule(.05f, .7f, material: metal)) });
            // The lamp hangs from the arm, outside the pole, so the pole does not shadow its own light.
            pole.AddChild(new Node("bulb") { Translation = new(.65f, 4.85f, 0), Mesh = MeshBuilder.ToMesh("bulb", MeshBuilder.Sphere(.16f, 16, 8, glow)) });
            // Spot lights shine down local -Z: turn -Z towards -Y.
            pole.AddChild(new Node("lamp")
            {
                Translation = new(.65f, 4.72f, 0),
                Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2),
                Light = new Light { Kind = LightKind.Spot, Color = new(1, .86f, .62f), Intensity = 420, Range = 24, InnerConeAngle = .32f, OuterConeAngle = .62f }
            });
        }
        var lantern = scene.Add(new Node("lantern") { Translation = new(-1.5f, 1.1f, 7), Mesh = MeshBuilder.ToMesh("lantern", MeshBuilder.Sphere(.12f, 16, 8, glow)) });
        lantern.AddChild(new Node("flame") { Light = new Light { Kind = LightKind.Point, Color = new(1, .55f, .25f), Intensity = 30, Range = 12 } });

        scene.Weather.FogDensity = .07f;
        scene.Weather.FogHeightFalloff = 6;
        scene.Weather.FogColor = new(.25f, .3f, .4f);
        scene.Weather.Wind.Speed = 3;
        return scene;
    }
}
