using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.WebGpu;

internal sealed partial class FrameBuilder
{
    // Every (mesh node, primitive, instance) in the order of the opaque batches: (pipeline, material, mesh), then scene order. The
    // opaque pass and the mirror keep this order when they filter, so they never sort per frame.
    private Item[] _parts = [];
    // Shadow casters in the order of the shadow batches: (shadow key, mesh), then scene order. Every pass filters it.
    private Item[] _shadowOrder = [];
    // Per-node scratch for the frame: joint offset of skinned nodes already written (-1: not yet).
    private int[] _jointOffsetOf = [];
    private readonly Dictionary<(Node, MeshPrimitive, int), Item> _partOf = [];

    /// <summary>
    /// Rebuilds the part table after a structure change or a material edit: resource ids, flags, slots and local bounds
    /// are looked up here once instead of every frame. Parts that survive keep their object, so their slot and pose do not
    /// move. Slots are requested here, which also marks them alive for the sweep that follows a structure change.
    /// </summary>
    private void RebuildParts()
    {
        var parts = new List<Item>();
        var seen = new HashSet<(Node, MeshPrimitive, int)>();
        foreach (var node in _meshNodes)
        {
            var root = node;
            while (root.Parent is not null) root = root.Parent;
            var nodeIndex = _index[node];
            // A node with instances draws one part per instance and none at the node itself.
            var (first, end) = node.Instances is { } instances ? (0, instances.Count) : (-1, 0);
            foreach (var primitive in node.Mesh!.Primitives)
            {
                if (primitive.VertexCount == 0) continue;
                var material = primitive.Material;
                var mesh = _resources.MeshId(primitive);
                var materialId = _resources.MaterialId(material);
                var pipeline = _resources.PipelineId(material, primitive.Topology);
                var blend = material?.AlphaMode == AlphaMode.Blend || material?.TransmissionFactor > 0;
                var solid = node.Name != "sg:ground"
                    && primitive.Topology is PrimitiveTopology.Triangles or PrimitiveTopology.TriangleStrip or PrimitiveTopology.TriangleFan;
                var (morphOffset, localBounds) = (_resources.MorphOffset(primitive), LocalBounds(primitive));
                for (var instance = first; instance < end; instance++)
                {
                    var key = (node, primitive, instance);
                    if (!seen.Add(key)) continue;
                    if (!_partOf.TryGetValue(key, out var part) || part.NodeIndex != nodeIndex || !ReferenceEquals(part.Root, root))
                        _partOf[key] = part = new Item(node, nodeIndex, root, primitive, _slots.Slot(node, primitive, instance), instance);
                    else _slots.Slot(node, primitive, instance);
                    part.Bind(pipeline, mesh, materialId, blend, solid, material?.AlphaMode == AlphaMode.Mask ? materialId : -1, morphOffset, localBounds);
                    parts.Add(part);
                }
            }
        }
        foreach (var key in _partOf.Keys.Where(key => !seen.Contains(key)).ToList()) _partOf.Remove(key);
        // Stable sorts: equal keys keep scene order, so the packet is deterministic.
        _parts = [.. parts.OrderBy(p => p.Pipeline).ThenBy(p => p.Material).ThenBy(p => p.Mesh)];
        _shadowOrder = [.. parts.Where(p => p.Casts).OrderBy(p => p.ShadowKey).ThenBy(p => p.Mesh)];
        if (_jointOffsetOf.Length != _order.Length) _jointOffsetOf = new int[_order.Length];
    }
}
