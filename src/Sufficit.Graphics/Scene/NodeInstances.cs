using System.Numerics;

namespace Sufficit.Graphics;

/// <summary>
/// Copies of a node's mesh drawn with one transform each (EXT_mesh_gpu_instancing): a forest, a crowd of chairs, bolts
/// on a machine. Each instance's translation, rotation and scale are applied in the node's space, before the node's own
/// transform; children are not instanced. A node with instances draws its mesh once per instance and not at the node
/// itself. Renderers batch the copies into instanced draws without creating a node per instance.
/// </summary>
public sealed class NodeInstances
{
    private readonly Vector3[] _translations;
    private readonly Quaternion[] _rotations;
    private readonly Vector3[] _scales;
    private bool[]? _hidden;
    private InstancePoses? _poses;

    /// <summary>Creates <paramref name="count"/> instances at the node's origin (identity transforms).</summary>
    public NodeInstances(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        (_translations, _rotations, _scales) = (new Vector3[count], new Quaternion[count], new Vector3[count]);
        Array.Fill(_rotations, Quaternion.Identity);
        Array.Fill(_scales, Vector3.One);
    }

    /// <summary>
    /// Creates instances from per-instance translations, rotations and scales. An empty span leaves that component at its
    /// default (zero, identity, one); the others must have the same length.
    /// </summary>
    public NodeInstances(ReadOnlySpan<Vector3> translations, ReadOnlySpan<Quaternion> rotations, ReadOnlySpan<Vector3> scales)
        : this(Math.Max(translations.Length, Math.Max(rotations.Length, scales.Length)))
    {
        var count = Count;
        if ((translations.Length != 0 && translations.Length != count) || (rotations.Length != 0 && rotations.Length != count)
            || (scales.Length != 0 && scales.Length != count))
            throw new ArgumentException("Instance translations, rotations and scales must have the same length (or be empty).");
        translations.CopyTo(_translations);
        for (var i = 0; i < rotations.Length; i++) _rotations[i] = Quaternion.Normalize(rotations[i]);
        scales.CopyTo(_scales);
    }

    /// <summary>Number of instances.</summary>
    public int Count => _translations.Length;

    /// <summary>
    /// Increases with every <see cref="Set"/>, so renderers notice moved instances without comparing transforms.
    /// </summary>
    public int Version { get; private set; }

    /// <summary>Translation of instance <paramref name="index"/> in the node's space.</summary>
    public Vector3 Translation(int index) => _translations[index];

    /// <summary>Rotation of instance <paramref name="index"/> (a unit quaternion).</summary>
    public Quaternion Rotation(int index) => _rotations[index];

    /// <summary>Scale of instance <paramref name="index"/>.</summary>
    public Vector3 Scale(int index) => _scales[index];

    /// <summary>Moves one instance.</summary>
    public void Set(int index, Vector3 translation, Quaternion rotation, Vector3 scale)
    {
        (_translations[index], _rotations[index], _scales[index]) = (translation, rotation, scale);
        Version++;
    }

    /// <summary>
    /// Per-instance joint palettes for a skinned node (a crowd), or null: every instance takes the pose of the node's
    /// <see cref="Node.Skin"/>. Must have <see cref="Count"/> palettes of the skin's joint count.
    /// </summary>
    public InstancePoses? Poses
    {
        get => _poses;
        set
        {
            if (value is not null && value.Count != Count)
                throw new ArgumentException($"The poses have {value.Count} palettes for {Count} instances.", nameof(value));
            _poses = value;
        }
    }

    /// <summary>Where renderers cull these instances (default <see cref="InstanceCulling.Automatic"/>).</summary>
    public InstanceCulling Culling { get; set; }

    /// <summary>
    /// Instances whose origin (their translation in world space) is farther than this from the camera (metres) are not
    /// drawn; 0 (the default) draws them at any distance. Grass and small props usually need a few tens of metres.
    /// </summary>
    public float DrawDistance { get; set; }

    /// <summary>
    /// Width (metres) of the band before <see cref="DrawDistance"/> over which instances shrink to nothing about their
    /// origin, so they fade out instead of popping (0: no fade).
    /// </summary>
    public float FadeDistance { get; set; }

    /// <summary>
    /// Instances whose origin is farther than this from the camera (metres) cast no shadow; 0 (the default) lets them cast
    /// up to the lighting's shadow distance. The shadow of grass or small props stops being visible long before the plants
    /// do, and every instance left out is one less in each shadow pass.
    /// </summary>
    public float ShadowDistance { get; set; }

    /// <summary>
    /// Scale of an instance whose origin is <paramref name="distance"/> metres from the camera: 1 up to the fade band, then down to 0 at
    /// <see cref="DrawDistance"/> along a smoothstep. Renderers apply it to the instance about its origin.
    /// </summary>
    public float Fade(float distance)
    {
        if (!(DrawDistance > 0) || !(FadeDistance > 0)) return 1;
        var t = Math.Clamp((distance - (DrawDistance - FadeDistance)) / FadeDistance, 0, 1);
        return 1 - t * t * (3 - 2 * t);
    }

    /// <summary>
    /// Increases with every <see cref="SetVisible"/> that changes an instance's visibility, so renderers and layouts notice
    /// it without comparing flags.
    /// </summary>
    public int VisibilityVersion { get; private set; }

    /// <summary>False when instance <paramref name="index"/> is hidden (<see cref="SetVisible"/>).</summary>
    public bool IsVisible(int index) => _hidden is null || !_hidden[index];

    /// <summary>
    /// Shows or hides one instance without rebuilding anything (a level of detail switched off, a character that left).
    /// A hidden instance is not drawn, picked or casting shadows.
    /// </summary>
    public void SetVisible(int index, bool visible)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
        if (IsVisible(index) == visible) return;
        (_hidden ??= new bool[Count])[index] = !visible;
        VisibilityVersion++;
    }

    /// <summary>Local matrix of instance <paramref name="index"/>: scale, then rotation, then translation.</summary>
    public Matrix4x4 Matrix(int index)
    {
        var r = Matrix4x4.CreateFromQuaternion(_rotations[index]);
        var (s, t) = (_scales[index], _translations[index]);
        return new Matrix4x4(
            r.M11 * s.X, r.M12 * s.X, r.M13 * s.X, 0,
            r.M21 * s.Y, r.M22 * s.Y, r.M23 * s.Y, 0,
            r.M31 * s.Z, r.M32 * s.Z, r.M33 * s.Z, 0,
            t.X, t.Y, t.Z, 1);
    }

    /// <summary>True when any instance has a translation other than zero.</summary>
    public bool HasTranslations => Array.Exists(_translations, static t => t != Vector3.Zero);

    /// <summary>True when any instance has a rotation other than identity.</summary>
    public bool HasRotations => Array.Exists(_rotations, static r => r != Quaternion.Identity);

    /// <summary>True when any instance has a scale other than one.</summary>
    public bool HasScales => Array.Exists(_scales, static s => s != Vector3.One);
}
