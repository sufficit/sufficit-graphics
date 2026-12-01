using System.Numerics;
using Sufficit.Graphics.Animation;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.Viewer;

/// <summary>
/// A procedural skinned character for the crowd demo and its tests: twelve joints (hips, spine, chest, head, arms, legs),
/// one primitive whose parts follow one joint each, vertex colours (shirt, trousers, skin), and two clips, "walk" (one
/// second) and "wave" (two seconds). Every call builds new joint nodes and clips; the meshes are shared, so characters
/// made one by one batch like the instances of a crowd.
/// </summary>
public static class Mannequin
{
    /// <summary>Joint names, parents and bind positions in the mesh's space (metres, facing +Z).</summary>
    internal static readonly (string Name, int Parent, Vector3 Position)[] Joints =
    [
        ("hips", -1, new(0, .95f, 0)), ("spine", 0, new(0, 1.1f, 0)), ("chest", 1, new(0, 1.3f, 0)), ("head", 2, new(0, 1.55f, 0)),
        ("upperArm.L", 2, new(.22f, 1.45f, 0)), ("foreArm.L", 4, new(.22f, 1.17f, 0)),
        ("upperArm.R", 2, new(-.22f, 1.45f, 0)), ("foreArm.R", 6, new(-.22f, 1.17f, 0)),
        ("thigh.L", 0, new(.1f, .92f, 0)), ("shin.L", 8, new(.1f, .5f, 0)),
        ("thigh.R", 0, new(-.1f, .92f, 0)), ("shin.R", 10, new(-.1f, .5f, 0)),
    ];

    private static readonly Vector4 Shirt = new(.75f, .22f, .16f, 1), Trousers = new(.16f, .2f, .32f, 1), Skin = new(.86f, .66f, .52f, 1);
    private static Mesh? _high, _low;

    /// <summary>The shared mesh: <paramref name="detail"/> true for the full one, false for the level of detail (fewer segments).</summary>
    public static Mesh Mesh(bool detail = true) => detail ? _high ??= Build(16, 8, "mannequin") : _low ??= Build(6, 3, "mannequin-low");

    /// <summary>
    /// Builds one character: <c>Root</c> holds the joint hierarchy and <c>Body</c> (the mesh node with the skin); the clips
    /// animate this character's joints.
    /// </summary>
    public static (Node Root, Node Body, AnimationClip Walk, AnimationClip Wave) Create(string name = "mannequin")
    {
        var root = new Node(name);
        var nodes = new Node[Joints.Length];
        var skin = new Skin { Name = name, InverseBindMatrices = new Matrix4x4[Joints.Length] };
        for (var j = 0; j < Joints.Length; j++)
        {
            var (jointName, parent, position) = Joints[j];
            nodes[j] = new Node(jointName) { Translation = parent < 0 ? position : position - Joints[parent].Position };
            (parent < 0 ? root : nodes[parent]).AddChild(nodes[j]);
            skin.Joints.Add(nodes[j]);
            skin.InverseBindMatrices[j] = Matrix4x4.CreateTranslation(-position);
        }
        skin.Skeleton = nodes[0];
        var body = root.AddChild(new Node("body") { Mesh = Mesh(), Skin = skin });
        return (root, body, Walk(nodes), Wave(nodes));
    }

    // One second: legs and arms swing in opposition, knees bend on the way forward, the hips bob twice.
    private static AnimationClip Walk(Node[] joints)
    {
        var clip = new AnimationClip { Name = "walk" };
        const int keys = 16;
        Rotate(clip, joints[8], keys, 1, t => Quaternion.CreateFromAxisAngle(Vector3.UnitX, -.45f * MathF.Sin(t * MathF.Tau)));
        Rotate(clip, joints[10], keys, 1, t => Quaternion.CreateFromAxisAngle(Vector3.UnitX, .45f * MathF.Sin(t * MathF.Tau)));
        Rotate(clip, joints[9], keys, 1, t => Quaternion.CreateFromAxisAngle(Vector3.UnitX, .7f * MathF.Max(0, MathF.Sin(t * MathF.Tau + 1.2f))));
        Rotate(clip, joints[11], keys, 1, t => Quaternion.CreateFromAxisAngle(Vector3.UnitX, .7f * MathF.Max(0, -MathF.Sin(t * MathF.Tau + 1.2f))));
        Rotate(clip, joints[4], keys, 1, t => Quaternion.CreateFromAxisAngle(Vector3.UnitX, .4f * MathF.Sin(t * MathF.Tau)));
        Rotate(clip, joints[6], keys, 1, t => Quaternion.CreateFromAxisAngle(Vector3.UnitX, -.4f * MathF.Sin(t * MathF.Tau)));
        Rotate(clip, joints[5], keys, 1, t => Quaternion.CreateFromAxisAngle(Vector3.UnitX, -.35f));
        Rotate(clip, joints[7], keys, 1, t => Quaternion.CreateFromAxisAngle(Vector3.UnitX, -.35f));
        Rotate(clip, joints[1], keys, 1, t => Quaternion.CreateFromAxisAngle(Vector3.UnitY, .12f * MathF.Sin(t * MathF.Tau)));
        Move(clip, joints[0], keys, 1, t => Joints[0].Position + new Vector3(0, .03f * MathF.Abs(MathF.Cos(t * MathF.Tau)), 0));
        return clip;
    }

    // Two seconds: the right arm up and the forearm waving, the head turning a little.
    private static AnimationClip Wave(Node[] joints)
    {
        var clip = new AnimationClip { Name = "wave" };
        const int keys = 16;
        Rotate(clip, joints[6], keys, 2, t => Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -2.6f));
        Rotate(clip, joints[7], keys, 2, t => Quaternion.CreateFromAxisAngle(Vector3.UnitZ, .5f * MathF.Sin(t * 2 * MathF.Tau)));
        Rotate(clip, joints[3], keys, 2, t => Quaternion.CreateFromAxisAngle(Vector3.UnitY, .3f * MathF.Sin(t * MathF.Tau)));
        Rotate(clip, joints[4], keys, 2, t => Quaternion.CreateFromAxisAngle(Vector3.UnitZ, .1f));
        return clip;
    }

    private static void Rotate(AnimationClip clip, Node target, int keys, float duration, Func<float, Quaternion> at)
    {
        var (times, values) = (new float[keys + 1], new float[(keys + 1) * 4]);
        for (var k = 0; k <= keys; k++)
        {
            var q = at((float)k / keys);
            (times[k], values[k * 4], values[k * 4 + 1], values[k * 4 + 2], values[k * 4 + 3]) = (duration * k / keys, q.X, q.Y, q.Z, q.W);
        }
        clip.Channels.Add(new AnimationChannel { Target = target, Path = AnimationPath.Rotation, Sampler = new AnimationSampler { Times = times, Values = values, Components = 4 } });
    }

    private static void Move(AnimationClip clip, Node target, int keys, float duration, Func<float, Vector3> at)
    {
        var (times, values) = (new float[keys + 1], new float[(keys + 1) * 3]);
        for (var k = 0; k <= keys; k++)
        {
            var p = at((float)k / keys);
            (times[k], values[k * 3], values[k * 3 + 1], values[k * 3 + 2]) = (duration * k / keys, p.X, p.Y, p.Z);
        }
        clip.Channels.Add(new AnimationChannel { Target = target, Path = AnimationPath.Translation, Sampler = new AnimationSampler { Times = times, Values = values } });
    }

    // The body as one primitive: each part is weighted fully to one joint (a jointed mannequin).
    private static Mesh Build(int segments, int rings, string name)
    {
        var (positions, normals, colors, joints, indices) = (new List<Vector3>(), new List<Vector3>(), new List<Vector4>(), new List<JointIndices>(), new List<uint>());
        void Add(MeshPrimitive part, Vector3 offset, int joint, Vector4 color)
        {
            var start = (uint)positions.Count;
            for (var v = 0; v < part.VertexCount; v++)
            {
                positions.Add(part.Positions[v] + offset);
                normals.Add(part.Normals![v]);
                colors.Add(color);
                joints.Add(new JointIndices((ushort)joint, 0, 0, 0));
            }
            foreach (var index in part.GetTriangleIndices()) indices.Add(start + index);
        }
        Add(MeshBuilder.Box(new(.32f, .2f, .18f)), new(0, .97f, 0), 0, Trousers);
        Add(MeshBuilder.Capsule(.15f, .3f, segments, rings / 2 + 1), new(0, 1.0f, 0), 1, Shirt);
        Add(MeshBuilder.Box(new(.38f, .26f, .2f)), new(0, 1.38f, 0), 2, Shirt);
        Add(MeshBuilder.Sphere(.11f, segments, rings), new(0, 1.68f, 0), 3, Skin);
        Add(MeshBuilder.Capsule(.04f, .12f, segments / 2 + 2, 2), new(0, 1.5f, 0), 3, Skin);
        foreach (var side in new[] { 1f, -1f })
        {
            var (arm, leg) = (side > 0 ? 4 : 6, side > 0 ? 8 : 10);
            Add(MeshBuilder.Capsule(.055f, .32f, segments, rings / 2 + 1), new(.22f * side, 1.14f, 0), arm, Shirt);
            Add(MeshBuilder.Capsule(.045f, .32f, segments, rings / 2 + 1), new(.22f * side, .86f, 0), arm + 1, Skin);
            Add(MeshBuilder.Capsule(.075f, .47f, segments, rings / 2 + 1), new(.1f * side, .46f, 0), leg, Trousers);
            Add(MeshBuilder.Capsule(.06f, .5f, segments, rings / 2 + 1), new(.1f * side, .02f, 0), leg + 1, Trousers);
            Add(MeshBuilder.Box(new(.1f, .06f, .24f)), new(.1f * side, .03f, .05f), leg + 1, Trousers);
        }
        var primitive = new MeshPrimitive
        {
            Positions = [.. positions], Normals = [.. normals], Colors = [.. colors], Joints = [.. joints],
            Weights = [.. Enumerable.Repeat(new Vector4(1, 0, 0, 0), positions.Count)], Indices = [.. indices],
            Material = new Material { Name = "mannequin", RoughnessFactor = .7f, MetallicFactor = 0 },
        };
        return MeshBuilder.ToMesh(name, primitive);
    }
}
