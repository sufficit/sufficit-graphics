using System.Numerics;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.Viewer;

/// <summary>
/// A scene that keeps changing after it was loaded: shapes with their own mesh and material appear on a ring, the oldest
/// ones leave, and materials are edited in place. The renderer follows without reloading (`demo=live`).
/// </summary>
internal sealed class LiveDemo
{
    private const int Capacity = 12;
    private readonly Queue<Node> _shapes = new();
    private double _clock;
    private int _step;

    /// <summary>Scene shown by the viewer.</summary>
    public Scene Scene { get; } = new() { Name = "live" };

    /// <summary>Shapes added since the start.</summary>
    public int Added => _step;

    public LiveDemo()
    {
        // A fixed pedestal keeps the framing stable while everything else comes and goes.
        var stone = new Material { Name = "stone", BaseColorFactor = new(.5f, .5f, .52f, 1), RoughnessFactor = .9f };
        Scene.Add(new Node("pedestal") { Translation = new(0, -.25f, 0), Mesh = MeshBuilder.ToMesh("pedestal", MeshBuilder.Box(new(9, .5f, 9), stone)) });
        for (var i = 0; i < 4; i++) Add();
    }

    /// <summary>Advances the demo: one change every quarter of a second.</summary>
    public void Update(double seconds)
    {
        _clock += seconds;
        while (_clock >= .25)
        {
            _clock -= .25;
            Add();
            if (_shapes.Count > Capacity) Scene.Nodes.Remove(_shapes.Dequeue());
            // Edit a material in place: the oldest shape fades towards white before it leaves.
            if (_shapes.Peek().Mesh!.Primitives[0].Material is { } fading)
                fading.BaseColorFactor = Vector4.Lerp(fading.BaseColorFactor, Vector4.One, .5f);
        }
    }

    /// <summary>Marks a picked shape: its material turns emissive.</summary>
    public static void Highlight(Node node)
    {
        if (node.Mesh?.Primitives[0].Material is { } material) material.EmissiveFactor = new(1, .6f, .1f);
    }

    private void Add()
    {
        var angle = _step * 2.399963f; // golden angle: successive shapes land far apart
        var hue = _step * .61803f % 1;
        var material = new Material
        {
            Name = $"paint{_step}", BaseColorFactor = new(Hue(hue), 1), MetallicFactor = _step % 3 == 0 ? 1 : 0, RoughnessFactor = .25f + _step % 4 * .2f
        };
        var geometry = (_step % 3) switch
        {
            0 => MeshBuilder.Sphere(.6f, 24, 12, material),
            1 => MeshBuilder.Box(new(1, 1, 1), material),
            _ => MeshBuilder.Capsule(.35f, 1.2f, material: material)
        };
        var node = new Node($"shape{_step}")
        {
            Translation = new(MathF.Cos(angle) * 3, .7f, MathF.Sin(angle) * 3),
            Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, angle),
            Mesh = MeshBuilder.ToMesh($"shape{_step}", geometry)
        };
        Scene.Add(node);
        _shapes.Enqueue(node);
        _step++;
    }

    private static Vector3 Hue(float h)
    {
        var k = new Vector3(0, 2f / 3, 1f / 3);
        var p = Vector3.Abs(new Vector3((h + k.X) % 1, (h + k.Y) % 1, (h + k.Z) % 1) * 6 - new Vector3(3));
        return Vector3.Clamp(p - Vector3.One, Vector3.Zero, Vector3.One);
    }
}
