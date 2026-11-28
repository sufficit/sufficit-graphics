using System.Numerics;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.WebGpu;

internal sealed partial class FrameBuilder
{
    /// <summary>One primitive of one visible node, before culling and batching.</summary>
    private sealed record Item(Node Node, MeshPrimitive Primitive, Matrix4x4 Model, Matrix4x4 Normal, uint JointOffset, bool Skinned,
        BoundingBox Bounds, float Depth, int Pipeline, int Mesh, int Material, bool Blend);
}
