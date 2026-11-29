using System.Numerics;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.WebGpu;

internal sealed partial class FrameBuilder
{
    /// <summary>One primitive of one visible node, before culling and batching. Instances are pooled and refilled each frame.</summary>
    private sealed class Item
    {
        internal Node Node { get; private set; } = null!;
        internal MeshPrimitive Primitive { get; private set; } = null!;
        internal Matrix4x4 Model { get; private set; }
        internal Matrix4x4 Normal { get; private set; }
        internal uint JointOffset { get; private set; }
        internal bool Skinned { get; private set; }
        internal BoundingBox Bounds { get; private set; }
        internal float Depth { get; private set; }
        internal int Pipeline { get; private set; }
        internal int Mesh { get; private set; }
        internal int Material { get; private set; }
        internal bool Blend { get; private set; }

        /// <summary>Wind parameters: bend (shared by the whole plant), base height, reference height, own flutter.</summary>
        internal Vector4 Wind { get; set; }

        /// <summary>Persistent GPU object slot.</summary>
        internal int Slot { get; set; }

        internal Item Set(Node node, MeshPrimitive primitive, Matrix4x4 model, Matrix4x4 normal, uint jointOffset, bool skinned,
            BoundingBox bounds, float depth, int pipeline, int mesh, int material, bool blend)
        {
            (Node, Primitive, Model, Normal, JointOffset, Skinned) = (node, primitive, model, normal, jointOffset, skinned);
            (Bounds, Depth, Pipeline, Mesh, Material, Blend) = (bounds, depth, pipeline, mesh, material, blend);
            (Wind, Slot) = (default, 0);
            return this;
        }
    }
}
