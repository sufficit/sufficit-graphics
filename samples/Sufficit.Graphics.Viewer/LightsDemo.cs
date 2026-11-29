using System.Numerics;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.Viewer;

/// <summary>
/// Night plaza lit by many coloured point lights and a few spot lights (`demo=lights&amp;count=`), for the clustered forward
/// lighting. The lamps drift slowly unless the query has `still=1`, so the clusters change every frame.
/// </summary>
internal sealed class LightsDemo
{
    private readonly List<(Node Lamp, Vector3 Home, float Phase)> _lamps = [];
    private double _time;

    /// <summary>Scene shown by the viewer.</summary>
    public Scene Scene { get; } = new() { Name = "lights" };

    /// <summary>Lights in the scene.</summary>
    public int Lights { get; }

    /// <param name="count">Point lights (rounded to a square grid).</param>
    public LightsDemo(int count)
    {
        var side = Math.Max(2, (int)MathF.Round(MathF.Sqrt(count)));
        var stone = new Material { Name = "stone", BaseColorFactor = new(.55f, .55f, .57f, 1), RoughnessFactor = .7f, MetallicFactor = 0 };
        var metal = new Material { Name = "metal", BaseColorFactor = new(.8f, .78f, .75f, 1), RoughnessFactor = .3f, MetallicFactor = 1 };
        var extent = side * 2.5f + 8;
        Scene.Add(new Node("ground") { Mesh = MeshBuilder.ToMesh("ground", MeshBuilder.Plane(extent, extent, stone)) });
        var column = MeshBuilder.ToMesh("column", MeshBuilder.Capsule(.25f, 2.4f, material: stone));
        var ball = MeshBuilder.ToMesh("ball", MeshBuilder.Sphere(.45f, 24, 12, metal));
        var bulb = MeshBuilder.ToMesh("bulb", MeshBuilder.Sphere(.06f, 8, 4, new Material { Name = "bulb", Unlit = true, EmissiveFactor = Vector3.One, EmissiveStrength = 8 }));
        for (var i = 0; i < side * side; i++)
        {
            var (x, z) = ((i % side - (side - 1) / 2f) * 2.5f, (i / side - (side - 1) / 2f) * 2.5f);
            Scene.Add(new Node("column") { Translation = new(x + 1.25f, 1.2f, z + 1.25f), Mesh = column });
            if (i % 3 == 0) Scene.Add(new Node("ball") { Translation = new(x - .6f, .45f, z + .6f), Mesh = ball });
            // Hues around the colour wheel, so overlapping lights mix.
            var hue = i * .61803f % 1;
            var color = new Vector3(Channel(hue), Channel(hue + 1 / 3f), Channel(hue + 2 / 3f));
            var home = new Vector3(x, .7f, z);
            var lamp = Scene.Add(new Node("lamp") { Translation = home, Mesh = bulb });
            lamp.AddChild(new Node("light") { Light = new Light { Kind = LightKind.Point, Color = color, Intensity = 4, Range = 3.5f } });
            _lamps.Add((lamp, home, i * 1.7f));
        }
        for (var s = 0; s < 4; s++)
        {
            var angle = s * MathF.PI / 2;
            Scene.Add(new Node("spot")
            {
                Translation = new(MathF.Cos(angle) * side * .8f, 7, MathF.Sin(angle) * side * .8f),
                Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2),
                Light = new Light { Kind = LightKind.Spot, Color = new(1, .9f, .75f), Intensity = 120, Range = 14, InnerConeAngle = .25f, OuterConeAngle = .45f },
            });
        }
        Lights = side * side + 4;
    }

    /// <summary>Moves the lamps along small circles.</summary>
    public void Update(double seconds)
    {
        _time += seconds;
        foreach (var (lamp, home, phase) in _lamps)
        {
            var t = (float)_time * .6f + phase;
            lamp.Translation = home + new Vector3(MathF.Cos(t) * .5f, MathF.Sin(t * 1.3f) * .2f, MathF.Sin(t) * .5f);
        }
    }

    private static float Channel(float hue)
    {
        var h = (hue % 1 + 1) % 1 * 6;
        return Math.Clamp(MathF.Abs(h - 3) - 1, 0, 1) * .85f + .15f;
    }
}
