using System.Numerics;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.WebGpu;

internal sealed partial class FrameBuilder
{
    /// <summary>One primitive of one visible node, before culling and batching.</summary>
    private sealed record Item(Node Node, MeshPrimitive Primitive, Matrix4x4 Model, Matrix4x4 Normal, uint JointOffset, bool Skinned,
        BoundingBox Bounds, float Depth, int Pipeline, int Mesh, int Material, bool Blend)
    {
        /// <summary>Wind parameters: bend (shared by the whole plant), base height, reference height, own flutter.</summary>
        internal Vector4 Wind { get; set; }

        /// <summary>Persistent GPU object slot.</summary>
        internal int Slot { get; set; }
    }
}
