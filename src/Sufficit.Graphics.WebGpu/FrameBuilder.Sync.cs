using System.Runtime.CompilerServices;

namespace Sufficit.Graphics.WebGpu;

internal sealed partial class FrameBuilder
{
    // Source roots mirrored at the start of the drawn scene; helper roots (the ground) follow them.
    private int _mirroredRoots;
    private ulong _signature, _materialSignature;
    private bool _flattened, _synced, _sweepSlots;

    /// <summary>
    /// Brings the builder and the resource registry up to date with the live scene: nodes, meshes, primitives, lights
    /// and materials added, removed or replaced since the last frame, and materials edited in place. The renderer calls
    /// it before uploading pending resources; <see cref="Build"/> calls it when nobody did. Geometry edited in place
    /// (the arrays of an existing primitive) is not detected: assign a new primitive instead.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal void Sync()
    {
        if (_synced) return;
        _synced = true;
        MirrorRoots();
        var (signature, materials) = (14695981039346656037UL, 14695981039346656037UL);
        foreach (var root in _scene.Nodes) Hash(root, ref signature, ref materials);
        var structure = !_flattened || signature != _signature;
        if (structure)
        {
            Flatten();
            (_signature, _flattened, _sweepSlots) = (signature, true, true);
        }
        // A reassigned material (a material variant, for example) keeps the flattened nodes, their slots and their
        // object entries: only the part table is rebuilt with the new material ids.
        var reassigned = materials != _materialSignature;
        _materialSignature = materials;
        // An edited material can need another pipeline (alpha mode, double sided) or new textures.
        if (_resources.RefreshMaterials() || structure || reassigned)
        {
            foreach (var node in _meshNodes)
                foreach (var primitive in node.Mesh!.Primitives) _resources.Include(primitive);
            // What nothing references any more is released, and its cached bounds with it.
            _resources.Collect(_meshNodes);
            foreach (var primitive in _resources.ReleasedPrimitives) _localBounds.Remove(primitive);
            RebuildParts();
        }
    }

    // The renderer draws a scene that starts with the roots of the source scene and ends with its own helpers.
    private void MirrorRoots()
    {
        if (ReferenceEquals(_scene, _source)) return;
        var (drawn, roots) = (_scene.Nodes, _source.Nodes);
        var same = _mirroredRoots == roots.Count;
        for (var i = 0; same && i < roots.Count; i++) same = ReferenceEquals(drawn[i], roots[i]);
        if (same) return;
        drawn.RemoveRange(0, _mirroredRoots);
        drawn.InsertRange(0, roots);
        _mirroredRoots = roots.Count;
    }

    // Identity of everything that decides the flattened order and the draw items (FNV-1a), and separately of the
    // material assigned to each primitive.
    private static void Hash(Node node, ref ulong hash, ref ulong materials)
    {
        Mix(ref hash, node);
        Mix(ref hash, node.Skin);
        Mix(ref hash, node.Light);
        // Instances: their object and count decide the parts; moved instances are found by NodeInstances.Version.
        Mix(ref hash, node.Instances);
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
