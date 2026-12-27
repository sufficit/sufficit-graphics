using System.Numerics;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// GPU culling of large instance sets (C29): vegetation and scattered props with thousands to a million instances. C#
/// decides which nodes go to the GPU (<see cref="IsGpu"/>: the executor can, the node asks for it or has at least
/// <see cref="Threshold"/> instances, and nothing in it needs the CPU path) and keeps everything else on the CPU, where each
/// instance is a draw item. For a GPU node C# uploads each instance's world matrix once (in runs of at most
/// <see cref="RecordsPerFrame"/> per frame, again when the node or its instances move) and sends per frame, per set (one
/// primitive of the node, at most <see cref="MaxPerSet"/> instances): a <see cref="SetWords"/>-word entry and two indirect
/// argument records. A compute pass whose WGSL C# owns (<c>WgslShaders.Cull</c>) tests every instance against the
/// draw distance and the camera frustum (main list) and against the shadow distance (shadow list, drawn by every shadow
/// pass), appends the visible ones to its region of the instance list and counts them into the arguments; each list is one
/// <c>drawIndexedIndirect</c>. The vertex shader recognises those entries by their top bit and builds the model and normal
/// matrices, the fade (<see cref="NodeInstances.Fade"/>) and the wind base from the record, as the CPU path does in C#.
/// </summary>
internal sealed partial class GpuInstanceSets
{
    /// <summary>Most instances in one set: the instance list entry keeps 20 bits for the instance and 11 for the set.</summary>
    internal const int MaxPerSet = 1 << 20, MaxSets = 1 << 11;

    /// <summary>Words of a set entry and of an indirect argument record (indexCount, instanceCount, firstIndex, baseVertex, firstInstance).</summary>
    internal const int SetWords = 32, ArgsWords = 5;

    /// <summary>Floats per instance record: the first three columns of the world matrix with the translation in w.</summary>
    internal const int RecordWords = 12;

    /// <summary>Instance count of a draw entry that is drawn indirectly; its first-instance word is the argument record.</summary>
    internal const uint Indirect = 0xFFFFFFFF;

    /// <summary>Top bit of an instance list entry written by the culling pass (set index &lt;&lt; 20 | instance).</summary>
    internal const uint CulledFlag = 0x80000000;

    private readonly List<CulledSet> _sets = [];
    private readonly List<CulledRecords> _records = [];
    private readonly HashSet<Node> _gpuNodes = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// The executor can cull on the GPU (compute, storage buffers in the vertex stage and the <c>indirect-first-instance</c>
    /// feature). When false every set stays on the CPU.
    /// </summary>
    internal bool Enabled { get; set; }

    /// <summary>Instance count from which an <see cref="InstanceCulling.Automatic"/> node is culled on the GPU (default 4096).</summary>
    internal int Threshold { get; set; } = 4096;

    /// <summary>Most instance records uploaded per frame (default 131,072, 6 MiB of packet).</summary>
    internal int RecordsPerFrame { get; set; } = 1 << 17;

    /// <summary>Sets culled on the GPU (after the last structure change).</summary>
    internal IReadOnlyList<CulledSet> Sets => _sets;

    /// <summary>Records the shared buffer holds, a power of two (header word 50).</summary>
    internal int RecordCapacity { get; private set; }

    /// <summary>Instances in the GPU sets (whether drawn or not).</summary>
    internal long Instances { get; private set; }

    /// <summary>True when the node's instances are culled on the GPU (decided at <see cref="Rebuild"/>).</summary>
    internal bool Contains(Node node) => _gpuNodes.Contains(node);

    /// <summary>
    /// Whether a node's instances go to the GPU: the executor can, the node asks for it (<see cref="InstanceCulling.Gpu"/>)
    /// or is <see cref="InstanceCulling.Automatic"/> with at least <see cref="Threshold"/> instances, and nothing in it needs
    /// the CPU path: no skin, poses or morph targets, triangle lists only, no blended or transmissive material.
    /// </summary>
    internal bool IsGpu(Node node)
    {
        if (!Enabled || node.Instances is not { Count: > 0 } instances || node.Mesh is not { } mesh) return false;
        if (instances.Culling == InstanceCulling.Cpu || (instances.Culling == InstanceCulling.Automatic && instances.Count < Threshold)) return false;
        if (node.Skin is not null || instances.Poses is not null || node.Name == "sg:ground") return false;
        foreach (var primitive in mesh.Primitives)
        {
            if (primitive.Topology != PrimitiveTopology.Triangles || primitive.Targets.Count > 0) return false;
            if (primitive.Material is { } m && (m.AlphaMode == AlphaMode.Blend || m.TransmissionFactor > 0)) return false;
        }
        return true;
    }

    /// <summary>
    /// Rebuilds the sets after a structure or material change: one per (GPU node, primitive, chunk of
    /// <see cref="MaxPerSet"/>), with resource ids, an object slot, bounds and wind. A node keeps its records (and what was
    /// uploaded) when it stays at the same place in the shared buffer.
    /// </summary>
    /// <param name="parts">Keeps the local bounds of every primitive between rebuilds.</param>
    internal void Rebuild(FrameScene scene, GpuResources resources, ObjectSlots slots, PartTable parts)
    {
        var previous = new Dictionary<Node, CulledRecords>(ReferenceEqualityComparer.Instance);
        foreach (var records in _records) previous[records.Node] = records;
        _sets.Clear(); _records.Clear(); _gpuNodes.Clear();
        var offset = 0;
        Instances = 0;
        foreach (var node in scene.MeshNodes)
        {
            if (!IsGpu(node)) continue;
            var count = node.Instances!.Count;
            if (_sets.Count + node.Mesh!.Primitives.Count * ((count + MaxPerSet - 1) / MaxPerSet) > MaxSets) continue;
            var index = scene.IndexOf(node);
            if (!previous.TryGetValue(node, out var records) || records.Offset != offset || records.NodeIndex != index)
                records = new CulledRecords(node, index) { Offset = offset };
            _records.Add(records);
            _gpuNodes.Add(node);
            offset += count;
            Instances += count;
            var plant = BoundingBox.Empty;
            var response = 0f;
            foreach (var primitive in node.Mesh.Primitives)
            {
                plant = plant.Include(parts.LocalBounds(primitive));
                response = Math.Max(response, primitive.Material?.WindResponse ?? 0);
            }
            foreach (var primitive in node.Mesh.Primitives)
            {
                if (primitive.VertexCount == 0) continue;
                var material = primitive.Material;
                var materialId = resources.MaterialId(material);
                for (var first = 0; first < count; first += MaxPerSet)
                    _sets.Add(new CulledSet(records, primitive, first, Math.Min(MaxPerSet, count - first), slots.Slot(node, primitive, -2 - first / MaxPerSet))
                    {
                        Pipeline = resources.PipelineId(node, primitive, material), Mesh = resources.MeshId(primitive), Material = materialId,
                        ShadowKey = material?.AlphaMode == AlphaMode.Mask ? materialId : -1, Casts = true,
                        IndexCount = (uint)(primitive.Indices?.Length ?? primitive.VertexCount), Local = parts.LocalBounds(primitive), Plant = plant,
                        Response = response, Flutter = material?.WindResponse ?? 0,
                    });
            }
        }
        RecordCapacity = offset == 0 ? 0 : (int)Math.Min(int.MaxValue, BitOperations.RoundUpToPowerOf2((uint)offset));
    }

    /// <summary>Forgets what was uploaded (the executor lost its copy: a full packet), so every record is sent again.</summary>
    internal void Reupload()
    {
        foreach (var records in _records) (records.Uploaded, records.Cursor, records.Version) = (0, 0, -1);
    }
}
