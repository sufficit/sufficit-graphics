using System.Numerics;
using Sufficit.Graphics.Animation;

namespace Sufficit.Graphics.Viewer;

/// <summary>
/// Skinned characters walking in rings and a few waving (`demo=crowd&amp;count=`): one <see cref="SkinnedCrowd"/> (instanced
/// skinning, poses in C# with a level of detail by distance and a simpler mesh past 30 m), or with <c>nodes</c> one
/// node hierarchy and <see cref="AnimationPlayer"/> per character, the path a scene without a crowd takes, for comparison.
/// With <c>names</c> each character carries an annotation with its name (labels placed by C#). Shadows are cast by the
/// simpler mesh at every distance (<see cref="SkinnedCrowd.ShadowMesh"/>) unless <c>shadowMesh</c> is false.
/// </summary>
public sealed class CrowdDemo
{
    private readonly (float Radius, float Angle, float Speed)[] _paths;
    private readonly List<AnimationPlayer> _players = [];
    private readonly List<Node> _roots = [];

    /// <summary>The scene shown by the viewer.</summary>
    public Scene Scene { get; } = new() { Name = "crowd" };

    /// <summary>The crowd, or null when every character is its own node hierarchy.</summary>
    public SkinnedCrowd? Crowd { get; }

    /// <summary>Number of characters.</summary>
    public int Count => _paths.Length;

    /// <param name="count">Characters.</param>
    /// <param name="nodes">One node hierarchy per character instead of a crowd.</param>
    /// <param name="names">One annotation per character, named "#index".</param>
    /// <param name="shadowMesh">The crowd casts its shadows with the simpler mesh (C32).</param>
    public CrowdDemo(int count, bool nodes = false, bool names = false, bool shadowMesh = true)
    {
        var random = new Random(5);
        _paths = new (float, float, float)[count];
        for (var c = 0; c < count; c++)
        {
            // Rings 2 m apart, one character every 1.5 m along a ring, alternate rings walking the other way.
            var ring = 0;
            for (var placed = 0; placed + RingCapacity(ring) <= c; ring++) placed += RingCapacity(ring);
            var waving = c % 7 == 3;
            _paths[c] = (3 + ring * 2f, random.NextSingle() * MathF.Tau, waving ? 0 : (ring % 2 == 0 ? 1 : -1) * (1.2f + random.NextSingle() * .3f));
        }
        var (template, body, walk, wave) = Mannequin.Create("template");
        if (!nodes)
        {
            Crowd = new SkinnedCrowd(body, count, [walk, wave], "crowd");
            Crowd.AddLevel(Mannequin.Mesh(false), 30);
            if (shadowMesh) Crowd.ShadowMesh = Mannequin.Mesh(false);
            Scene.Add(Crowd.Root);
            for (var c = 0; c < count; c++)
            {
                var speed = _paths[c].Speed;
                if (speed == 0) Crowd.Play(c, 1, random.NextSingle() * 2);
                else Crowd.Play(c, 0, random.NextSingle(), Math.Abs(speed) / 1.3f);
            }
        }
        else
            for (var c = 0; c < count; c++)
            {
                var (root, _, ownWalk, ownWave) = Mannequin.Create($"walker{c}");
                var player = new AnimationPlayer { Speed = _paths[c].Speed == 0 ? 1 : Math.Abs(_paths[c].Speed) / 1.3f };
                player.Play(_paths[c].Speed == 0 ? ownWave : ownWalk);
                player.Time = random.NextSingle();
                _players.Add(player);
                _roots.Add(root);
                Scene.Add(root);
            }
        if (names)
            for (var c = 0; c < count; c++)
                Scene.Annotations.Add(Crowd is not null
                    ? new Annotation($"#{c}", new Vector3(0, 1.95f, 0), Crowd.Levels[0].Node) { Instance = c, Occlude = false }
                    : new Annotation($"#{c}", new Vector3(0, 1.95f, 0), _roots[c]) { Occlude = false });
        Update(0, new Vector3(0, 20, 40), Matrix4x4.Identity);
    }

    private static int RingCapacity(int ring) => (int)((3 + ring * 2f) * MathF.Tau / 1.5f);

    /// <summary>Advances the walkers and their clips; <paramref name="viewer"/> and <paramref name="viewProjection"/> drive the level of detail.</summary>
    public void Update(double seconds, Vector3 viewer, Matrix4x4 viewProjection)
    {
        var dt = (float)seconds;
        for (var c = 0; c < _paths.Length; c++)
        {
            var (radius, angle, speed) = _paths[c];
            angle += speed / radius * dt;
            _paths[c].Angle = angle;
            var position = new Vector3(MathF.Cos(angle) * radius, 0, MathF.Sin(angle) * radius);
            // Face along the path (the mannequin looks down +Z); waving characters face the centre.
            var heading = speed == 0 ? MathF.Atan2(-position.X, -position.Z) : MathF.Atan2(-MathF.Sin(angle) * Math.Sign(speed), MathF.Cos(angle) * Math.Sign(speed));
            var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, heading);
            if (Crowd is not null) Crowd.Place(c, position, rotation);
            else
            {
                (_roots[c].Translation, _roots[c].Rotation) = (position, rotation);
                _players[c].Update(dt);
            }
        }
        Crowd?.Update(dt, viewer, viewProjection);
    }
}
