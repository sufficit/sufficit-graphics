using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Effects;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.Tests;

/// <summary>Shared test scenes: a forest for batching and budgets, and scenes that exercise every section of the frame
/// packet and every pass of the executors.</summary>
internal static class TestScenes
{
    /// <summary>A forest-like scene: many nodes sharing two meshes and two materials, spread beyond the view.</summary>
    internal static Scene Forest(int count)
    {
        var scene = new Scene();
        var bark = new Material { Name = "bark" };
        var leaves = new Material { Name = "leaves", BaseColorFactor = new(.2f, .6f, .2f, 1) };
        var trunk = MeshBuilder.ToMesh("trunk", MeshBuilder.Capsule(.2f, 2, material: bark));
        var crown = MeshBuilder.ToMesh("crown", MeshBuilder.Sphere(1, 16, 8, leaves));
        var side = (int)Math.Ceiling(Math.Sqrt(count));
        for (var i = 0; i < count; i++)
        {
            var tree = scene.Add(new Node($"tree{i}") { Translation = new((i % side - side / 2) * 4, 0, (i / side - side / 2) * 4), Mesh = trunk });
            tree.AddChild(new Node("crown") { Translation = new(0, 2.5f, 0), Mesh = crown });
        }
        return scene;
    }

    /// <summary>A low-poly unit sphere node, not yet added to a scene.</summary>
    internal static Node Ball(string name, Vector3 at, Material? material = null) =>
        new(name) { Translation = at, Mesh = MeshBuilder.ToMesh(name, MeshBuilder.Sphere(1, 12, 6, material)) };

    /// <summary>A lit box on a ground plane: opaque draws, cascades and the default sun.</summary>
    internal static Scene Box()
    {
        var scene = new Scene();
        var red = new Material { Name = "red", BaseColorFactor = new(.8f, .1f, .1f, 1), RoughnessFactor = .5f };
        scene.Add(new Node("box") { Mesh = MeshBuilder.ToMesh("box", MeshBuilder.Box(Vector3.One, red)) });
        return scene;
    }

    /// <summary>
    /// Every path at once: opaque, blended, alpha-masked and transmissive materials, a sun with cascades, a spot light and a lantern with their shadows,
    /// a water surface with its mirror pass and rain.
    /// </summary>
    internal static Scene Everything()
    {
        var scene = new Scene();
        scene.Add(new Node("floor") { Translation = new(0, -.5f, 0), Mesh = MeshBuilder.ToMesh("floor", MeshBuilder.Plane(30, 30)) });
        scene.Add(new Node("crate") { Translation = new(1.5f, .5f, 0), Mesh = MeshBuilder.ToMesh("crate", MeshBuilder.Box(Vector3.One)) });
        var glass = new Material { Name = "glass", TransmissionFactor = 1, RoughnessFactor = .05f };
        scene.Add(new Node("glass") { Translation = new(-1.5f, .6f, 0), Mesh = MeshBuilder.ToMesh("glass", MeshBuilder.Sphere(.5f, 16, 8, glass)) });
        var veil = new Material { Name = "veil", AlphaMode = AlphaMode.Blend, BaseColorFactor = new(.2f, .4f, 1, .5f) };
        scene.Add(new Node("veil") { Translation = new(0, .6f, 1.5f), Mesh = MeshBuilder.ToMesh("veil", MeshBuilder.Box(new(1, 1, .1f), veil)) });
        var cut = new Material { Name = "cut", AlphaMode = AlphaMode.Mask, AlphaCutoff = .5f, BaseColorFactor = new(1, 1, 1, .4f) };
        scene.Add(new Node("cut") { Translation = new(0, .6f, -1.5f), Mesh = MeshBuilder.ToMesh("cut", MeshBuilder.Box(new(1, 1, .1f), cut)) });
        var globe = scene.Add(new Node("globe") { Translation = new(0, 1.5f, 0), Mesh = MeshBuilder.ToMesh("globe", MeshBuilder.Sphere(.15f, 12, 6)) });
        globe.AddChild(new Node("flame") { Light = new Light { Kind = LightKind.Point, Intensity = 20, Range = 8 } });
        // A street lamp: a spot light pointing down gets its own shadow pass.
        scene.Add(new Node("lamp")
        {
            Translation = new(-3, 3, -2), Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2),
            Light = new Light { Kind = LightKind.Spot, Intensity = 60, Range = 10, OuterConeAngle = .6f }
        });
        // A scene with lights gets no default sun: this one drives the cascades.
        scene.Add(new Node("sun") { Rotation = Quaternion.CreateFromYawPitchRoll(.6f, -.9f, 0), Light = new Light { Kind = LightKind.Directional, Intensity = 3 } });
        scene.Water.Add(new WaterSurface { Center = new(0, -.2f, 6), Size = new(10, 6), Resolution = 8 });
        scene.Weather.Rain = .2f;
        return scene;
    }
}
