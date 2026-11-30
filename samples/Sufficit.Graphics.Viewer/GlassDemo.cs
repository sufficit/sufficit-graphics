using System.Numerics;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.Viewer;

/// <summary>
/// Transmissive shadows: glass objects (a thick amber sphere with volume attenuation, a thin blue pane, a green capsule)
/// beside an opaque crate on a light floor, under a sun, a spot light and a point light.
/// </summary>
public static class GlassDemo
{
    public static Scene Create()
    {
        var scene = new Scene { Name = "glass" };
        var floor = new Material { Name = "floor", BaseColorFactor = new(.55f, .55f, .53f, 1), MetallicFactor = 0, RoughnessFactor = .7f };
        var crate = new Material { Name = "crate", BaseColorFactor = new(.75f, .72f, .68f, 1), MetallicFactor = 0, RoughnessFactor = .6f };
        var amber = new Material
        {
            Name = "amber", TransmissionFactor = 1, RoughnessFactor = .05f, MetallicFactor = 0, ThicknessFactor = 1,
            AttenuationColor = new(1, .55f, .15f), AttenuationDistance = .6f
        };
        var blue = new Material { Name = "pane", BaseColorFactor = new(.35f, .6f, 1, 1), TransmissionFactor = 1, RoughnessFactor = .1f, MetallicFactor = 0, DoubleSided = true };
        var green = new Material
        {
            Name = "green", BaseColorFactor = new(.45f, 1, .5f, 1), TransmissionFactor = .9f, RoughnessFactor = .15f, MetallicFactor = 0, ThicknessFactor = .3f,
            AttenuationColor = new(.5f, .9f, .5f), AttenuationDistance = .5f
        };
        scene.Add(new Node("floor") { Mesh = MeshBuilder.ToMesh("floor", MeshBuilder.Plane(16, 16, floor)) });
        scene.Add(new Node("amber") { Translation = new(-1.3f, .75f, 0), Mesh = MeshBuilder.ToMesh("amber", MeshBuilder.Sphere(.5f, 32, 16, amber)) });
        scene.Add(new Node("pane")
        {
            Translation = new(.2f, .7f, .2f), Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, .5f),
            Mesh = MeshBuilder.ToMesh("pane", MeshBuilder.Box(new Vector3(.9f, 1.2f, .03f), blue))
        });
        scene.Add(new Node("green") { Translation = new(1.6f, .7f, -.8f), Mesh = MeshBuilder.ToMesh("green", MeshBuilder.Capsule(.3f, 1.2f, material: green)) });
        scene.Add(new Node("crate") { Translation = new(1.7f, .35f, 1), Mesh = MeshBuilder.ToMesh("crate", MeshBuilder.Box(new Vector3(.7f), crate)) });
        // A scene with lights gets no default sun: this one casts the cascades.
        scene.Add(new Node("sun")
        {
            Rotation = Quaternion.CreateFromYawPitchRoll(.5f, -.85f, 0),
            Light = new Light { Kind = LightKind.Directional, Color = new(1, .97f, .92f), Intensity = 2.5f }
        });
        // Spot lights shine down local -Z: turn -Z towards -Y.
        scene.Add(new Node("lamp")
        {
            Translation = new(1.6f, 3.5f, -.6f), Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2),
            Light = new Light { Kind = LightKind.Spot, Intensity = 25, Range = 8, InnerConeAngle = .3f, OuterConeAngle = .5f }
        });
        scene.Add(new Node("lantern")
        {
            Translation = new(-2.2f, 1.6f, 1.2f),
            Light = new Light { Kind = LightKind.Point, Color = new(1, .9f, .8f), Intensity = 6, Range = 6 }
        });
        return scene;
    }
}
