using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// The draw items of the scene: one per (mesh node, primitive, instance), with the resource ids, flags, object slot and
/// local bounds looked up once per structure change or material edit instead of every frame, kept in the orders the
/// batches need so nothing is sorted per frame.
/// </summary>
internal sealed class PartTable
{
    private readonly Dictionary<ObjectSlotKey, DrawItem> _partOf = [];
    private int _rebuild;
    private readonly Dictionary<MeshPrimitive, BoundingBox> _localBounds = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// Every (mesh node, primitive, instance) in the order of the opaque batches: (pipeline, material, mesh), then scene
    /// order. The opaque pass and the mirror keep this order when they filter, so they never sort per frame.
    /// </summary>
    internal DrawItem[] Parts { get; private set; } = [];

    /// <summary>Shadow casters in the order of the shadow batches: (shadow key, mesh), then scene order. Every pass filters it.</summary>
    internal DrawItem[] ShadowOrder { get; private set; } = [];

    /// <summary>
    /// Rebuilds the table after a structure change or a material edit. Parts that survive keep their object, so their slot
    /// and pose do not move. Slots are requested here, which also marks them alive for the sweep that follows a structure
    /// change.
    /// </summary>
    internal void Rebuild(FrameScene scene, GpuResources resources, ObjectSlots slots, GpuInstanceSets? gpu = null)
    {
        var parts = new List<DrawItem>(Parts.Length);
        var (added, addedCasters) = (new List<DrawItem>(), new List<DrawItem>());
        var stamp = ++_rebuild;
        foreach (var node in scene.MeshNodes)
        {
            // Instances culled on the GPU have no draw items (GpuInstanceSets draws them).
            if (gpu?.Contains(node) == true) continue;
            var root = node;
            while (root.Parent is not null) root = root.Parent;
            var nodeIndex = scene.IndexOf(node);
            // A node with instances draws one part per instance and none at the node itself.
            var (first, end) = node.Instances is { } instances ? (0, instances.Count) : (-1, 0);
            var primitives = node.Mesh!.Primitives;
            for (var index = 0; index < primitives.Count; index++)
            {
                var primitive = primitives[index];
                if (primitive.VertexCount == 0) continue;
                var material = primitive.Material;
                var mesh = resources.MeshId(primitive);
                var shadowMesh = resources.ShadowMeshId(node, primitive, index);
                var materialId = resources.MaterialId(material);
                var pipeline = resources.PipelineId(node, primitive, material);
                var blend = material?.AlphaMode == AlphaMode.Blend || material?.TransmissionFactor > 0;
                var solid = node.Name != "sg:ground"
                    && primitive.Topology is PrimitiveTopology.Triangles or PrimitiveTopology.TriangleStrip or PrimitiveTopology.TriangleFan;
                var (morphOffset, localBounds) = (resources.MorphOffset(primitive), LocalBounds(primitive));
                for (var instance = first; instance < end; instance++)
                {
                    var key = new ObjectSlotKey(node, primitive, instance);
                    var (kept, cast) = (false, false);
                    if (_partOf.TryGetValue(key, out var part) && ReferenceEquals(part.Root, root))
                    {
                        if (part.Rebuild == stamp) continue;
                        // Another node came or went before this one: only its place in the flattened order changed.
                        part.NodeIndex = nodeIndex;
                        slots.Keep(part.Slot);
                        (kept, cast) = (true, part.Casts);
                    }
                    else _partOf[key] = part = new DrawItem(node, nodeIndex, root, primitive, slots.Slot(node, primitive, instance), instance);
                    (part.Rebuild, part.Order) = (stamp, parts.Count);
                    part.Bind(pipeline, mesh, materialId, blend, solid, material?.AlphaMode == AlphaMode.Mask ? materialId : -1, morphOffset, localBounds, shadowMesh);
                    parts.Add(part);
                    if (!kept) added.Add(part);
                    if (part.Casts && !cast) addedCasters.Add(part);
                }
            }
        }
        // Every listed part is in the dictionary once, so equal counts mean that nothing left the scene.
        if (_partOf.Count > parts.Count)
            foreach (var (key, part) in _partOf) if (part.Rebuild != stamp) _partOf.Remove(key);
        // Equal keys keep scene order (DrawItem.Order breaks the ties), so the packet is deterministic.
        Parts = Ordered(Parts, parts, added, stamp, casters: false, ByBatch);
        parts.RemoveAll(static part => !part.Casts);
        ShadowOrder = Ordered(ShadowOrder, parts, addedCasters, stamp, casters: true, ByShadowBatch);
    }

    /// <summary>
    /// The <paramref name="listed"/> parts in batch order. One tile that comes or goes leaves the order of all the others
    /// alone, so only the <paramref name="added"/> parts are sorted and then merged into the previous order. Kept parts can
    /// still change places (a new material, nodes moved within the scene): the result is checked, and sorted in full then.
    /// </summary>
    private static DrawItem[] Ordered(DrawItem[] previous, List<DrawItem> listed, List<DrawItem> added, int stamp, bool casters, Comparison<DrawItem> order)
    {
        added.Sort(order);
        var merged = new DrawItem[listed.Count];
        var (count, next, sorted) = (0, 0, true);
        foreach (var part in previous)
        {
            if (part.Rebuild != stamp || casters && !part.Casts) continue;
            while (next < added.Count && order(added[next], part) < 0) Append(added[next++]);
            Append(part);
            if (!sorted) break;
        }
        while (sorted && next < added.Count) Append(added[next++]);
        if (sorted && count == merged.Length) return merged;
        listed.CopyTo(merged);
        Array.Sort(merged, order);
        return merged;

        void Append(DrawItem part)
        {
            if (count == merged.Length || count > 0 && order(merged[count - 1], part) > 0) sorted = false;
            else merged[count++] = part;
        }
    }

    private static readonly Comparison<DrawItem> ByBatch = static (a, b) =>
        a.Pipeline != b.Pipeline ? a.Pipeline.CompareTo(b.Pipeline)
        : a.Material != b.Material ? a.Material.CompareTo(b.Material)
        : a.Mesh != b.Mesh ? a.Mesh.CompareTo(b.Mesh) : a.Order.CompareTo(b.Order);

    private static readonly Comparison<DrawItem> ByShadowBatch = static (a, b) =>
        a.ShadowKey != b.ShadowKey ? a.ShadowKey.CompareTo(b.ShadowKey)
        : a.ShadowMesh != b.ShadowMesh ? a.ShadowMesh.CompareTo(b.ShadowMesh) : a.Order.CompareTo(b.Order);

    /// <summary>Local bounds of a primitive, cached; morph targets can move vertices, so the fully weighted deltas are included.</summary>
    internal BoundingBox LocalBounds(MeshPrimitive primitive)
    {
        if (!_localBounds.TryGetValue(primitive, out var box))
        {
            box = primitive.Bounds;
            foreach (var target in primitive.Targets)
                if (target.Positions is { } deltas)
                    for (var v = 0; v < Math.Min(deltas.Length, primitive.VertexCount); v++) box = box.Include(primitive.Positions[v] + deltas[v]);
            _localBounds[primitive] = box;
        }
        return box;
    }

    /// <summary>Drops the cached bounds of primitives nothing references any more.</summary>
    internal void Forget(List<MeshPrimitive> released)
    {
        foreach (var primitive in released) _localBounds.Remove(primitive);
    }
}
