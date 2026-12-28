using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// The resource ids, flags and local bounds of one primitive of a node, shared by its instances, with what they were looked
/// up from. A part whose inputs are the same keeps its binding, so a node that comes or goes costs the others no lookups.
/// </summary>
internal sealed class PartBinding
{
    private readonly Material? _source;
    private readonly Skin? _skin;
    private readonly InstancePoses? _poses;
    private readonly PrimitiveTopology _topology;
    private readonly int _targets, _materialEdits;
    private readonly bool _sways, _ground;

    internal int Pipeline { get; }
    internal int Mesh { get; }
    internal int Material { get; }
    internal bool Blend { get; }
    internal bool Solid { get; }
    internal int ShadowMesh { get; }
    internal int ShadowKey { get; }
    internal int MorphOffset { get; }
    internal BoundingBox LocalBounds { get; }

    internal PartBinding(Node node, MeshPrimitive primitive, int index, bool sways, GpuResources resources, BoundingBox localBounds)
    {
        var material = primitive.Material;
        (_source, _skin, _poses, _topology) = (material, node.Skin, node.Instances?.Poses, primitive.Topology);
        (_targets, _materialEdits, _sways, _ground) = (primitive.Targets.Count, resources.MaterialEdits, sways, IsGround(node));
        Mesh = resources.MeshId(primitive);
        ShadowMesh = resources.ShadowMeshId(node, primitive, index);
        Material = resources.MaterialId(material);
        Pipeline = resources.PipelineId(node, primitive, material);
        Blend = material?.AlphaMode == AlphaMode.Blend || material?.TransmissionFactor > 0;
        Solid = !_ground && _topology is PrimitiveTopology.Triangles or PrimitiveTopology.TriangleStrip or PrimitiveTopology.TriangleFan;
        ShadowKey = material?.AlphaMode == AlphaMode.Mask ? Material : -1;
        (MorphOffset, LocalBounds) = (resources.MorphOffset(primitive), localBounds);
    }

    /// <summary>
    /// Looking everything up again would give the same binding. The mesh id and the local bounds need no check: they stay
    /// for as long as a listed part uses the primitive.
    /// </summary>
    internal bool Holds(Node node, MeshPrimitive primitive, int index, bool sways, GpuResources resources) =>
        _materialEdits == resources.MaterialEdits && ReferenceEquals(_source, primitive.Material) && _sways == sways
        && ReferenceEquals(_skin, node.Skin) && ReferenceEquals(_poses, node.Instances?.Poses)
        && _topology == primitive.Topology && _targets == primitive.Targets.Count && _ground == IsGround(node)
        && ShadowMesh == (node.ShadowMesh is null ? Mesh : resources.ShadowMeshId(node, primitive, index));

    private static bool IsGround(Node node) => node.Name == "sg:ground";
}
