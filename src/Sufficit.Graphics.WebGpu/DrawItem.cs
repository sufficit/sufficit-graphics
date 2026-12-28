using System.Numerics;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// One primitive of one mesh node, or of one instance of it (<see cref="Node.Instances"/>). What only changes with the scene
/// structure or a material edit (ids, flags, slot, local bounds) is filled by <see cref="PartTable.Rebuild"/>; the pose
/// (matrices, bounds, depth, wind, visibility) is refreshed every frame by <see cref="PartCollector.Collect"/>.
/// </summary>
internal sealed class DrawItem
{
    internal Node Node { get; private set; } = null!;
    internal MeshPrimitive Primitive { get; private set; } = null!;
    /// <summary>Index of <see cref="Node"/> in the flattened node arrays.</summary>
    internal int NodeIndex { get; set; }
    /// <summary>The <see cref="PartTable.Rebuild"/> that last listed the part, and its place in scene order there.</summary>
    internal int Rebuild { get; set; }
    internal int Order { get; set; }
    /// <summary>Root of <see cref="Node"/>: parts of one plant bend together in the wind.</summary>
    internal Node Root { get; private set; } = null!;
    internal int Pipeline { get; private set; }
    internal int Mesh { get; private set; }
    internal int Material { get; private set; }
    internal bool Blend { get; private set; }
    /// <summary>Filled triangles of a node other than the helper ground: they can shadow (depth or, if transmissive, tint).</summary>
    internal bool Solid { get; private set; }
    /// <summary>Solid and not blended, with geometry to cast with: drawn into the shadow depth maps.</summary>
    internal bool Casts => Solid && !Blend && ShadowMesh >= 0;
    /// <summary>
    /// The mesh drawn into the shadow maps: <see cref="Mesh"/>, or the matching primitive of the node's shadow proxy
    /// (<see cref="Node.ShadowMesh"/>); -1 when the proxy has no such primitive.
    /// </summary>
    internal int ShadowMesh { get; private set; }
    /// <summary>Material id for alpha-masked casters (their silhouette is cut in the shadow pass), -1 for solid ones.</summary>
    internal int ShadowKey { get; private set; }
    /// <summary>First vec4 row of the morph deltas, or -1 without targets.</summary>
    internal int MorphOffset { get; private set; }
    internal BoundingBox LocalBounds { get; private set; }

    /// <summary>Index in <see cref="Node.Instances"/>, or -1 for a node drawn once.</summary>
    internal int Instance { get; }
    /// <summary>Instance matrix and its inverse, valid for <see cref="InstanceVersion"/> of the node's instances.</summary>
    internal Matrix4x4 InstanceMatrix { get; private set; }
    internal Matrix4x4 InstanceInverse { get; private set; }
    internal int InstanceVersion { get; private set; } = -1;
    /// <summary>The pose (model, normal matrix, bounds) is from a frame where neither the node nor the instance moved.</summary>
    internal bool Posed { get; set; }
    /// <summary>Scale of the instance in its draw-distance fade band (<see cref="NodeInstances.Fade"/>), 1 outside it.</summary>
    internal float Fade { get; set; } = 1;
    /// <summary>The model matrix changed this frame (the object entry must be rebuilt).</summary>
    internal bool Moved { get; set; }

    /// <summary>Persistent GPU object slot.</summary>
    internal int Slot { get; private set; }

    internal bool Visible { get; set; }
    /// <summary>Beyond its node's <see cref="NodeInstances.ShadowDistance"/> this frame: left out of the shadow passes.</summary>
    internal bool ShadowFar { get; set; }
    /// <summary>An animated caster beyond <see cref="RenderQuality.DynamicShadowDistance"/> this frame: left out of the shadow passes.</summary>
    internal bool AnimatedFar { get; set; }
    internal Matrix4x4 Model { get; set; }
    internal Matrix4x4 Normal { get; set; }
    internal uint JointOffset { get; set; }
    internal bool Skinned { get; set; }
    internal BoundingBox Bounds { get; set; }
    internal float Depth { get; set; }

    /// <summary>Wind parameters: bend (shared by the whole plant), base height, reference height, own flutter.</summary>
    internal Vector4 Wind { get; set; }
    /// <summary>The <see cref="PlantWind.Version"/> the wind was read from; 0 before the first frame.</summary>
    internal int WindVersion { get; set; }

    /// <summary>The object entry was written at least once, with <see cref="WrittenWind"/> as its wind.</summary>
    internal bool Written { get; set; }
    internal Vector4 WrittenWind { get; set; }
    /// <summary>The material press response in the written object entry.</summary>
    internal float WrittenPress { get; set; }
    /// <summary>The packed ground cover range and depth in the written object entry.</summary>
    internal uint WrittenCover { get; set; }

    internal DrawItem(Node node, int nodeIndex, Node root, MeshPrimitive primitive, int slot, int instance = -1)
    {
        (Node, NodeIndex, Root, Primitive, Slot, Instance) = (node, nodeIndex, root, primitive, slot, instance);
    }

    /// <summary>Reads the instance transform again when the node's instances changed; true when it did.</summary>
    internal bool RefreshInstance(NodeInstances instances)
    {
        if (InstanceVersion == instances.Version) return false;
        InstanceMatrix = instances.Matrix(Instance);
        InstanceInverse = Matrix4x4.Invert(InstanceMatrix, out var inverse) ? inverse : Matrix4x4.Identity;
        InstanceVersion = instances.Version;
        return true;
    }

    /// <summary>What the ids, flags and local bounds were copied from; null before the first <see cref="Bind"/>.</summary>
    internal PartBinding? Binding { get; private set; }

    internal void Bind(PartBinding binding)
    {
        if (ReferenceEquals(Binding, binding)) return;
        // Kept world bounds come from the local ones: new local bounds need a new pose.
        if (binding.LocalBounds.Min != LocalBounds.Min || binding.LocalBounds.Max != LocalBounds.Max) Posed = false;
        Binding = binding;
        (Pipeline, Mesh, Material, Blend, Solid) = (binding.Pipeline, binding.Mesh, binding.Material, binding.Blend, binding.Solid);
        (ShadowKey, MorphOffset, LocalBounds, ShadowMesh) = (binding.ShadowKey, binding.MorphOffset, binding.LocalBounds, binding.ShadowMesh);
    }
}
