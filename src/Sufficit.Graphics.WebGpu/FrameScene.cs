using System.Numerics;
using System.Runtime.CompilerServices;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// The live scene as the frame builder sees it: the drawn scene mirrored from the source, its identity hashed every frame,
/// the nodes flattened parents-first when that identity changes, and per frame the world matrices, effective visibility,
/// the nodes that moved and their inverses (recomputed only when the world matrix changed). Owns everything indexed by
/// flattened node.
/// </summary>
internal sealed class FrameScene
{
    private readonly Scene _scene;
    // Source roots mirrored at the start of the drawn scene; helper roots (the ground) follow them.
    private int _mirroredRoots;
    private ulong _signature, _materialSignature;
    private bool _flattened;
    private readonly Dictionary<Node, int> _index = new(ReferenceEqualityComparer.Instance);
    // Inverse world per node, recomputed only when the world matrix changed since the last frame.
    private Matrix4x4[] _inverseArray = [];
    private Matrix4x4[] _inverseOf = [];
    // The transform each world matrix was composed from: a node that kept it, under a parent that did not move, keeps its matrix.
    private (Vector3 Translation, Quaternion Rotation, Vector3 Scale)[] _composedFrom = [];

    /// <param name="scene">Scene as drawn (may add helper nodes such as the ground).</param>
    /// <param name="source">Scene that owns weather and water.</param>
    internal FrameScene(Scene scene, Scene source)
    {
        (_scene, Source) = (scene, source);
        _mirroredRoots = source.Nodes.Count;
    }

    /// <summary>Scene that owns weather and water.</summary>
    internal Scene Source { get; }

    /// <summary>Nodes flattened parents-first.</summary>
    internal Node[] Order { get; private set; } = [];

    /// <summary>Flattened index of each node's parent (-1 for roots).</summary>
    internal int[] Parent { get; private set; } = [];

    /// <summary>World matrix per flattened node, refreshed by <see cref="UpdateWorld"/>.</summary>
    internal Matrix4x4[] WorldArray { get; private set; } = [];

    /// <summary>Effective visibility per node (its own flag and every ancestor's), refreshed with the world matrices.</summary>
    internal bool[] VisibleArray { get; private set; } = [];

    /// <summary>Nodes whose world matrix changed this frame: parts of the others keep the object entry already sent.</summary>
    internal bool[] MovedArray { get; private set; } = [];

    /// <summary>Nodes with a mesh, in flattened order.</summary>
    internal List<Node> MeshNodes { get; private set; } = [];

    /// <summary>Nodes with a light, in flattened order.</summary>
    internal List<Node> Lights { get; private set; } = [];

    /// <summary>
    /// Mirrors the source roots, hashes the identity of everything that decides the flattened order and the draw items, and
    /// flattens again when it changed. Returns true on a structure change; <paramref name="reassigned"/> tells whether the
    /// material assigned to any primitive changed (a material variant, for example).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal bool Refresh(out bool reassigned)
    {
        MirrorRoots();
        var (signature, materials) = (14695981039346656037UL, 14695981039346656037UL);
        foreach (var root in _scene.Nodes) Hash(root, ref signature, ref materials);
        var structure = !_flattened || signature != _signature;
        if (structure)
        {
            Flatten();
            (_signature, _flattened) = (signature, true);
        }
        reassigned = materials != _materialSignature;
        _materialSignature = materials;
        return structure;
    }

    /// <summary>Index of a node in the flattened arrays.</summary>
    internal int IndexOf(Node node) => _index[node];

    /// <summary>World matrix of a node this frame.</summary>
    internal Matrix4x4 World(Node node) => WorldArray[_index[node]];

    /// <summary>Inverse world matrix of flattened node <paramref name="i"/>, cached while its world matrix is unchanged.</summary>
    internal Matrix4x4 InverseAt(int i)
    {
        if (!_inverseOf[i].Equals(WorldArray[i]))
        {
            Matrix4x4.Invert(WorldArray[i], out _inverseArray[i]);
            _inverseOf[i] = WorldArray[i];
        }
        return _inverseArray[i];
    }

    /// <summary>Refreshes the world matrices, the moved flags and the effective visibility of every node.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal void UpdateWorld()
    {
        var (order, parents, worlds, moved, visible) = (Order, Parent, WorldArray, MovedArray, VisibleArray);
        var composed = _composedFrom;
        for (var i = 0; i < order.Length; i++)
        {
            var node = order[i];
            var parent = parents[i];
            // Hidden nodes hide their descendants: parents come first in the flattened order.
            visible[i] = node.Visible && (parent < 0 || visible[parent]);
            ref var from = ref composed[i];
            var (translation, rotation, scale) = (node.Translation, node.Rotation, node.Scale);
            if ((parent < 0 || !moved[parent]) && from.Translation == translation && from.Rotation == rotation && from.Scale == scale)
            {
                moved[i] = false;
                continue;
            }
            from = (translation, rotation, scale);
            var local = Compose(node);
            var world = parent < 0 ? local : local * worlds[parent];
            moved[i] = !world.Equals(worlds[i]);
            worlds[i] = world;
        }
    }

    /// <summary>A node and every ancestor are visible.</summary>
    internal static bool IsVisible(Node node)
    {
        for (var n = node; n is not null; n = n.Parent) if (!n.Visible) return false;
        return true;
    }

    // The renderer draws a scene that starts with the roots of the source scene and ends with its own helpers.
    private void MirrorRoots()
    {
        if (ReferenceEquals(_scene, Source)) return;
        var (drawn, roots) = (_scene.Nodes, Source.Nodes);
        var same = _mirroredRoots == roots.Count;
        for (var i = 0; same && i < roots.Count; i++) same = ReferenceEquals(drawn[i], roots[i]);
        if (same) return;
        drawn.RemoveRange(0, _mirroredRoots);
        drawn.InsertRange(0, roots);
        _mirroredRoots = roots.Count;
    }

    private void Flatten()
    {
        var order = new List<Node>();
        var parent = new List<int>();
        var meshNodes = new List<Node>();
        var lights = new List<Node>();
        _index.Clear();
        foreach (var root in _scene.Nodes)
            foreach (var node in root.Traverse())
            {
                _index[node] = order.Count;
                parent.Add(node.Parent is { } p && _index.TryGetValue(p, out var pi) ? pi : -1);
                order.Add(node);
                if (node.Mesh is not null) meshNodes.Add(node);
                if (node.Light is not null) lights.Add(node);
            }
        (MeshNodes, Lights) = (meshNodes, lights);
        Order = [.. order];
        Parent = [.. parent];
        WorldArray = new Matrix4x4[Order.Length];
        VisibleArray = new bool[Order.Length];
        // Every node counts as moved on the first frame after a flatten (its world matrix starts at zero).
        MovedArray = new bool[Order.Length];
        _inverseArray = new Matrix4x4[Order.Length];
        _inverseOf = new Matrix4x4[Order.Length];
        _composedFrom = new (Vector3, Quaternion, Vector3)[Order.Length];
        // NaN never equals anything, so every node composes its matrix on the first frame.
        Array.Fill(_composedFrom, (new Vector3(float.NaN), default, default));
        // NaN never equals anything, so every node computes its inverse on the first frame.
        Array.Fill(_inverseOf, new Matrix4x4(float.NaN, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0));
    }

    // Scale, rotation, translation composed directly (rows of R scaled by S, translation in the last row).
    private static Matrix4x4 Compose(Node node)
    {
        var r = Matrix4x4.CreateFromQuaternion(node.Rotation);
        var s = node.Scale;
        var t = node.Translation;
        return new Matrix4x4(
            r.M11 * s.X, r.M12 * s.X, r.M13 * s.X, 0,
            r.M21 * s.Y, r.M22 * s.Y, r.M23 * s.Y, 0,
            r.M31 * s.Z, r.M32 * s.Z, r.M33 * s.Z, 0,
            t.X, t.Y, t.Z, 1);
    }

    // Identity of everything that decides the flattened order and the draw items (FNV-1a), and separately of the
    // material assigned to each primitive.
    private static void Hash(Node node, ref ulong hash, ref ulong materials)
    {
        Mix(ref hash, node);
        Mix(ref hash, node.Skin);
        Mix(ref hash, node.Light);
        // The shadow proxy decides the shadow draws of the node's parts.
        if (node.ShadowMesh is { } proxy)
        {
            Mix(ref hash, proxy);
            foreach (var primitive in proxy.Primitives) Mix(ref hash, primitive);
        }
        // Instances: their object and count decide the parts; moved instances are found by NodeInstances.Version.
        Mix(ref hash, node.Instances);
        Mix(ref hash, node.Instances?.Poses);
        hash = (hash ^ (uint)(node.Instances?.Count ?? 0)) * 1099511628211UL;
        if (node.Mesh is { } mesh)
        {
            Mix(ref hash, mesh);
            foreach (var primitive in mesh.Primitives)
            {
                Mix(ref hash, primitive);
                Mix(ref materials, primitive);
                Mix(ref materials, primitive.Material);
                hash = (hash ^ (uint)primitive.VertexCount) * 1099511628211UL;
            }
        }
        var children = node.Children;
        hash = (hash ^ (uint)children.Count) * 1099511628211UL;
        for (var i = 0; i < children.Count; i++) Hash(children[i], ref hash, ref materials);
    }

    private static void Mix(ref ulong hash, object? value) =>
        hash = (hash ^ (value is null ? 0u : (uint)RuntimeHelpers.GetHashCode(value))) * 1099511628211UL;
}
