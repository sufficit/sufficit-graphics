using System.Numerics;

namespace Sufficit.Graphics;

/// <summary>Transform node of the scene graph. Rotation is a unit quaternion; scale is per axis.</summary>
public sealed class Node
{
    private readonly List<Node> _children = [];

    /// <summary>Creates a node.</summary>
    public Node(string? name = null) => Name = name;

    /// <summary>Optional name.</summary>
    public string? Name { get; set; }
    /// <summary>Local translation.</summary>
    public Vector3 Translation { get; set; }
    /// <summary>Local rotation.</summary>
    public Quaternion Rotation { get; set; } = Quaternion.Identity;
    /// <summary>Local scale.</summary>
    public Vector3 Scale { get; set; } = Vector3.One;
    /// <summary>Parent node, or null for roots.</summary>
    public Node? Parent { get; private set; }
    /// <summary>Children in order.</summary>
    public IReadOnlyList<Node> Children => _children;
    /// <summary>Mesh drawn at this node.</summary>
    public Mesh? Mesh { get; set; }
    /// <summary>
    /// A simpler mesh that casts this node's shadows instead of <see cref="Mesh"/>, or null (the default): primitive k of
    /// it replaces primitive k of the mesh in the shadow maps, and primitives it does not have cast nothing, so one merged
    /// primitive is the cheapest. It takes the node's transform, instances and skin (same joint indices), so it must
    /// cover the same shape; primitives with morph targets and alpha-masked ones keep casting with their own geometry.
    /// A mesh without any primitive turns the node's shadow off, whatever its materials and targets.
    /// Shadow passes cost vertices, not pixels: a crowd or a detailed model casts the same shadow with a fraction of them.
    /// </summary>
    public Mesh? ShadowMesh { get; set; }
    /// <summary>Skin used by <see cref="Mesh"/>.</summary>
    public Skin? Skin { get; set; }
    /// <summary>Camera at this node.</summary>
    public Camera? Camera { get; set; }
    /// <summary>Light at this node.</summary>
    public Light? Light { get; set; }
    /// <summary>Morph weights overriding <see cref="Mesh.MorphWeights"/>.</summary>
    public float[]? MorphWeights { get; set; }
    /// <summary>
    /// Copies of <see cref="Mesh"/>, each with its own transform in this node's space (EXT_mesh_gpu_instancing). When
    /// set, the mesh is drawn once per instance instead of once at the node; children are not instanced.
    /// </summary>
    public NodeInstances? Instances { get; set; }
    /// <summary>Hidden nodes and their descendants are not drawn.</summary>
    public bool Visible { get; set; } = true;
    /// <summary>Free-form application data.</summary>
    public Dictionary<string, string> Extras { get; } = new(StringComparer.Ordinal);

    /// <summary>Local matrix composed as scale, then rotation, then translation.</summary>
    public Matrix4x4 LocalMatrix
    {
        get => Matrix4x4.CreateScale(Scale) * Matrix4x4.CreateFromQuaternion(Rotation) * Matrix4x4.CreateTranslation(Translation);
        set
        {
            if (!Matrix4x4.Decompose(value, out var scale, out var rotation, out var translation))
                throw new ArgumentException("Matrix cannot be decomposed into translation, rotation and scale.", nameof(value));
            (Scale, Rotation, Translation) = (scale, Quaternion.Normalize(rotation), translation);
        }
    }

    /// <summary>World matrix through all ancestors.</summary>
    public Matrix4x4 WorldMatrix => Parent is null ? LocalMatrix : LocalMatrix * Parent.WorldMatrix;

    /// <summary>
    /// World matrix of one instance of the mesh (<see cref="Instances"/>): the instance's matrix, then the node's world
    /// matrix. An index of -1 (or a node without instances) gives <see cref="WorldMatrix"/>.
    /// </summary>
    public Matrix4x4 InstanceWorldMatrix(int instance) =>
        instance >= 0 && Instances is { } instances && instance < instances.Count ? instances.Matrix(instance) * WorldMatrix : WorldMatrix;

    /// <summary>World-space position.</summary>
    public Vector3 WorldPosition => WorldMatrix.Translation;

    /// <summary>Appends a child, detaching it from its previous parent.</summary>
    public Node AddChild(Node child)
    {
        ArgumentNullException.ThrowIfNull(child);
        for (var ancestor = this; ancestor is not null; ancestor = ancestor.Parent)
            if (ReferenceEquals(ancestor, child)) throw new InvalidOperationException("A node cannot be its own ancestor.");
        child.Parent?._children.Remove(child);
        child.Parent = this;
        _children.Add(child);
        return child;
    }

    /// <summary>Removes a child. Returns false when it is not a child of this node.</summary>
    public bool RemoveChild(Node child)
    {
        if (!_children.Remove(child)) return false;
        child.Parent = null;
        return true;
    }

    /// <summary>This node and all descendants, depth first.</summary>
    public IEnumerable<Node> Traverse()
    {
        var stack = new Stack<Node>();
        stack.Push(this);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            yield return node;
            for (var i = node._children.Count - 1; i >= 0; i--) stack.Push(node._children[i]);
        }
    }

    /// <summary>First descendant (or self) with the given name.</summary>
    public Node? Find(string name) => Traverse().FirstOrDefault(n => n.Name == name);

    /// <summary>Points local -Z at <paramref name="target"/> (camera and light convention), keeping +Y up.</summary>
    public void LookAt(Vector3 target, Vector3? up = null)
    {
        var view = Matrix4x4.CreateLookAt(Translation, target, up ?? Vector3.UnitY);
        Matrix4x4.Invert(view, out var world);
        Rotation = Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(world));
    }

    /// <inheritdoc />
    public override string ToString() => Name ?? "(node)";
}
