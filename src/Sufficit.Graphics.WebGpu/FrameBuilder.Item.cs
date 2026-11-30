using System.Numerics;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.WebGpu;

internal sealed partial class FrameBuilder
{
    /// <summary>
    /// One primitive of one mesh node. What only changes with the scene structure or a material edit (ids, flags, slot,
    /// local bounds) is filled by <see cref="RebuildParts"/>; the pose (matrices, bounds, depth, wind, visibility) is
    /// refreshed every frame by <c>Collect</c>.
    /// </summary>
    private sealed class Item
    {
        internal Node Node { get; private set; } = null!;
        internal MeshPrimitive Primitive { get; private set; } = null!;
        /// <summary>Index of <see cref="Node"/> in the flattened node arrays.</summary>
        internal int NodeIndex { get; private set; }
        /// <summary>Root of <see cref="Node"/>: parts of one plant bend together in the wind.</summary>
        internal Node Root { get; private set; } = null!;
        internal int Pipeline { get; private set; }
        internal int Mesh { get; private set; }
        internal int Material { get; private set; }
        internal bool Blend { get; private set; }
        /// <summary>Filled triangles of a node other than the helper ground: they can shadow (depth or, if transmissive, tint).</summary>
        internal bool Solid { get; private set; }
        /// <summary>Solid and not blended: drawn into the shadow depth maps.</summary>
        internal bool Casts => Solid && !Blend;
        /// <summary>Material id for alpha-masked casters (their silhouette is cut in the shadow pass), -1 for solid ones.</summary>
        internal int ShadowKey { get; private set; }
        /// <summary>First vec4 row of the morph deltas, or -1 without targets.</summary>
        internal int MorphOffset { get; private set; }
        internal BoundingBox LocalBounds { get; private set; }

        /// <summary>Persistent GPU object slot.</summary>
        internal int Slot { get; private set; }

        internal bool Visible { get; set; }
        internal Matrix4x4 Model { get; set; }
        internal Matrix4x4 Normal { get; set; }
        internal uint JointOffset { get; set; }
        internal bool Skinned { get; set; }
        internal BoundingBox Bounds { get; set; }
        internal float Depth { get; set; }

        /// <summary>Wind parameters: bend (shared by the whole plant), base height, reference height, own flutter.</summary>
        internal Vector4 Wind { get; set; }

        /// <summary>The object entry was written at least once, with <see cref="WrittenWind"/> as its wind.</summary>
        internal bool Written { get; set; }
        internal Vector4 WrittenWind { get; set; }

        internal Item(Node node, int nodeIndex, Node root, MeshPrimitive primitive, int slot)
        {
            (Node, NodeIndex, Root, Primitive, Slot) = (node, nodeIndex, root, primitive, slot);
        }

        internal void Bind(int pipeline, int mesh, int material, bool blend, bool solid, int shadowKey, int morphOffset, BoundingBox localBounds) =>
            (Pipeline, Mesh, Material, Blend, Solid, ShadowKey, MorphOffset, LocalBounds) = (pipeline, mesh, material, blend, solid, shadowKey, morphOffset, localBounds);
    }
}
