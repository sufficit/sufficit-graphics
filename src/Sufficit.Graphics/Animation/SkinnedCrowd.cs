using System.Numerics;
using System.Runtime.CompilerServices;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.Animation;

/// <summary>
/// Many animated copies of one skinned character drawn as instances of one node (a crowd): the characters share the
/// mesh, materials and skin layout, and each has its own transform, clip, time and joint palette
/// (<see cref="NodeInstances.Poses"/>). Poses are evaluated here, in C#, straight into the palettes, without a node per
/// joint per character; renderers draw every character sharing a mesh and material in one instanced draw. Add
/// <see cref="Root"/> to a scene, place the characters with <see cref="Place"/>, pick clips with <see cref="Play"/> and call
/// <see cref="Update"/> once per frame with the viewer's position and view-projection: it advances the clips, evaluates
/// the poses that are due (<see cref="Lod"/>: fewer updates far away and outside the view) and switches the mesh levels
/// (<see cref="AddLevel"/>). Steady updates allocate nothing.
/// </summary>
public sealed partial class SkinnedCrowd
{
    private readonly int _jointCount;
    private readonly Matrix4x4[] _inverseBind;
    private readonly int[] _parent, _order;
    private readonly Matrix4x4[] _rootBase;
    private readonly Vector3[] _restTranslation, _restScale;
    private readonly Quaternion[] _restRotation;
    private readonly CrowdClip[] _clips;
    private readonly int[] _clip;
    private readonly float[] _time, _speed;
    private readonly bool[] _stale;
    private readonly Matrix4x4[] _model;
    private readonly List<CrowdLevel> _levels = [];
    private readonly Vector4[] _planes = new Vector4[5];
    private long _frame;

    /// <summary>
    /// Creates <paramref name="count"/> characters from a skinned template: <paramref name="template"/> has the mesh and
    /// the <see cref="Skin"/>, whose joint nodes hold the rest pose, and <paramref name="clips"/> animate those joint nodes
    /// (as read from a glTF file). The template itself is not drawn or changed; joint ancestors outside the skin keep the
    /// transform they have now. Every character starts at the origin with the first clip at time 0.
    /// </summary>
    /// <param name="template">Node with <see cref="Node.Mesh"/> and <see cref="Node.Skin"/>.</param>
    /// <param name="count">Number of characters.</param>
    /// <param name="clips">Clips the characters can play (at least one).</param>
    /// <param name="name">Name of <see cref="Root"/>.</param>
    public SkinnedCrowd(Node template, int count, IReadOnlyList<AnimationClip> clips, string? name = null)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(clips);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (template.Mesh is null || template.Skin is not { Joints.Count: > 0 } skin)
            throw new ArgumentException("The template needs a mesh and a skin with joints.", nameof(template));
        if (clips.Count == 0) throw new ArgumentException("A crowd needs at least one clip.", nameof(clips));
        _jointCount = skin.Joints.Count;
        var index = new Dictionary<Node, int>(ReferenceEqualityComparer.Instance);
        for (var j = 0; j < _jointCount; j++) index.TryAdd(skin.Joints[j], j);
        if (!Matrix4x4.Invert(template.WorldMatrix, out var inverseMesh)) inverseMesh = Matrix4x4.Identity;
        (_parent, _rootBase, _inverseBind) = (new int[_jointCount], new Matrix4x4[_jointCount], new Matrix4x4[_jointCount]);
        (_restTranslation, _restRotation, _restScale) = (new Vector3[_jointCount], new Quaternion[_jointCount], new Vector3[_jointCount]);
        var depth = new int[_jointCount];
        for (var j = 0; j < _jointCount; j++)
        {
            var joint = skin.Joints[j];
            _parent[j] = joint.Parent is { } parent && index.TryGetValue(parent, out var p) ? p : -1;
            // A root joint's ancestors do not animate here: their transform relative to the mesh is a constant.
            _rootBase[j] = _parent[j] < 0 ? (joint.Parent?.WorldMatrix ?? Matrix4x4.Identity) * inverseMesh : Matrix4x4.Identity;
            _inverseBind[j] = skin.InverseBind(j);
            (_restTranslation[j], _restRotation[j], _restScale[j]) = (joint.Translation, joint.Rotation, joint.Scale);
            for (var a = joint.Parent; a is not null; a = a.Parent) if (index.ContainsKey(a)) depth[j]++;
        }
        // Parents before children, so one pass composes every joint.
        _order = [.. Enumerable.Range(0, _jointCount).OrderBy(j => depth[j])];
        _clips = [.. clips.Select(c => new CrowdClip(c, index))];
        (_clip, _time, _speed, _stale) = (new int[count], new float[count], new float[count], new bool[count]);
        Array.Fill(_speed, 1);
        Array.Fill(_stale, true);
        _model = new Matrix4x4[_jointCount];
        Poses = new InstancePoses(count, _jointCount);
        Root = new Node(name ?? "crowd");
        AddMeshLevel(template.Mesh, 0, template.Skin);
        Poses.Bounds = PoseBounds(template.Mesh);
        for (var c = 0; c < count; c++) Evaluate(c);
    }

    /// <summary>Node to add to the scene; the mesh levels are its children.</summary>
    public Node Root { get; }

    /// <summary>The joint palettes of every character, shared by the level nodes.</summary>
    public InstancePoses Poses { get; }

    /// <summary>Number of characters.</summary>
    public int Count => _clip.Length;

    /// <summary>Joint matrices per character.</summary>
    public int JointCount => _jointCount;

    /// <summary>Number of clips.</summary>
    public int ClipCount => _clips.Length;

    /// <summary>How often poses are evaluated by distance and visibility.</summary>
    public CrowdLod Lod { get; set; } = new();

    /// <summary>The mesh levels in order of distance: the template's mesh first, then those of <see cref="AddLevel"/>.</summary>
    public IReadOnlyList<CrowdLevel> Levels => _levels;

    /// <summary>
    /// A simpler mesh with the template's skin layout that casts every character's shadow, whatever its level
    /// (<see cref="Node.ShadowMesh"/> of each level's node), or null: each level casts with its own mesh.
    /// </summary>
    public Mesh? ShadowMesh
    {
        get => _levels[0].Node.ShadowMesh;
        set
        {
            foreach (var level in _levels) level.Node.ShadowMesh = value;
        }
    }

    /// <summary>Poses evaluated by the last <see cref="Update"/>.</summary>
    public int Evaluated { get; private set; }

    /// <summary>Characters inside the view at the last <see cref="Update"/>.</summary>
    public int InView { get; private set; }

    /// <summary>Clip played by a character.</summary>
    public int ClipOf(int character) => _clip[character];

    /// <summary>Playback time of a character in seconds.</summary>
    public float TimeOf(int character) => _time[character];

    /// <summary>
    /// Plays clip <paramref name="clip"/> on a character from <paramref name="time"/> at <paramref name="speed"/>; it loops.
    /// The pose is evaluated on the next <see cref="Update"/> whatever the level of detail.
    /// </summary>
    public void Play(int character, int clip, float time = 0, float speed = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(clip);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(clip, _clips.Length);
        (_clip[character], _time[character], _speed[character], _stale[character]) = (clip, Wrap(time, _clips[clip].Duration), speed, true);
    }

    /// <summary>Moves a character (its transform in <see cref="Root"/>'s space), in every level.</summary>
    public void Place(int character, Vector3 position, Quaternion rotation, Vector3? scale = null)
    {
        foreach (var level in _levels) level.Node.Instances!.Set(character, position, rotation, scale ?? Vector3.One);
    }

    /// <summary>
    /// Adds a simpler mesh with the same skin layout (joint indices of the template's skin), drawn instead of the previous
    /// level from <paramref name="fromDistance"/> metres on (farther than the previous level's distance).
    /// </summary>
    public CrowdLevel AddLevel(Mesh mesh, float fromDistance) => AddMeshLevel(mesh, fromDistance, _levels[0].Node.Skin!);

    private CrowdLevel AddMeshLevel(Mesh mesh, float fromDistance, Skin skin)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        if (_levels.Count > 0 && !(fromDistance > _levels[^1].FromDistance))
            throw new ArgumentException("Each level starts farther than the previous one.", nameof(fromDistance));
        var instances = new NodeInstances(Count) { Poses = Poses };
        if (_levels.Count > 0)
        {
            var first = _levels[0].Node.Instances!;
            for (var c = 0; c < Count; c++) instances.Set(c, first.Translation(c), first.Rotation(c), first.Scale(c));
            // Until the next update decides, the nearest level draws every character.
            for (var c = 0; c < Count; c++) instances.SetVisible(c, false);
        }
        var node = Root.AddChild(new Node($"{Root.Name} lod{_levels.Count}")
        {
            Mesh = mesh, Skin = skin, Instances = instances, ShadowMesh = _levels.Count > 0 ? _levels[0].Node.ShadowMesh : null
        });
        var level = new CrowdLevel(node, fromDistance);
        _levels.Add(level);
        return level;
    }

    /// <summary>
    /// Advances every character's clip by <paramref name="deltaSeconds"/> (times its speed), evaluates the poses that are due
    /// (<see cref="Lod"/>) and shows each character in the level of its distance.
    /// </summary>
    /// <param name="deltaSeconds">Time since the last update.</param>
    /// <param name="viewer">Camera position in world space.</param>
    /// <param name="viewProjection">View times projection of the frame (row-vector convention), for the in-view test.</param>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public void Update(float deltaSeconds, Vector3 viewer, Matrix4x4 viewProjection)
    {
        _frame++;
        SetPlanes(viewProjection);
        var (evaluated, inView) = (0, 0);
        var root = Root.WorldMatrix;
        var instances = _levels[0].Node.Instances!;
        var bounds = Poses.Bounds;
        var (center, extent) = (bounds.Center, bounds.Size.Length() * .5f);
        var rootScale = MaxScale(root);
        for (var c = 0; c < Count; c++)
        {
            _time[c] = Wrap(_time[c] + deltaSeconds * _speed[c], _clips[_clip[c]].Duration);
            // Keep the matrix in a local before transforming (the .NET 10 OSR note in AGENTS.md).
            var world = instances.Matrix(c);
            world *= root;
            var middle = Vector3.Transform(center, world);
            var radius = extent * MaxScale(instances.Scale(c)) * rootScale;
            var distance = Vector3.Distance(middle, viewer);
            var visible = InFrustum(middle, radius);
            if (visible) inView++;
            if (_stale[c] || CrowdLod.IsDue(c, _frame, Lod.Interval(distance, visible)))
            {
                Evaluate(c);
                evaluated++;
            }
            for (var l = 0; l < _levels.Count; l++)
                _levels[l].Node.Instances!.SetVisible(c, distance >= (l == 0 ? float.NegativeInfinity : _levels[l].FromDistance)
                    && (l + 1 == _levels.Count || distance < _levels[l + 1].FromDistance));
        }
        (Evaluated, InView) = (evaluated, inView);
    }

    private static float Wrap(float time, float duration)
    {
        if (!(duration > 0)) return 0;
        time %= duration;
        return time < 0 ? time + duration : time;
    }

    private static float MaxScale(Vector3 scale) => Math.Max(Math.Abs(scale.X), Math.Max(Math.Abs(scale.Y), Math.Abs(scale.Z)));

    private static float MaxScale(Matrix4x4 m) => MathF.Sqrt(Math.Max(m.M11 * m.M11 + m.M12 * m.M12 + m.M13 * m.M13,
        Math.Max(m.M21 * m.M21 + m.M22 * m.M22 + m.M23 * m.M23, m.M31 * m.M31 + m.M32 * m.M32 + m.M33 * m.M33)));

    // Bounds of the joints over every clip (sampled), padded by the mesh's bind-pose size for the flesh around the bones,
    // as renderers pad a skinned node's joints.
    private BoundingBox PoseBounds(Mesh mesh)
    {
        var box = BoundingBox.Empty;
        for (var clip = 0; clip < _clips.Length; clip++)
            for (var step = 0; step <= 16; step++)
            {
                Pose(clip, _clips[clip].Duration * step / 16, Span<Matrix4x4>.Empty);
                for (var j = 0; j < _jointCount; j++) box = box.Include(_model[j].Translation);
            }
        var pad = mesh.Bounds.Size.Length() * .15f;
        return box.IsEmpty ? mesh.Bounds : new BoundingBox(box.Min - new Vector3(pad), box.Max + new Vector3(pad));
    }
}
