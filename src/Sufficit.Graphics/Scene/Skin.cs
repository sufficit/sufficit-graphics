using System.Numerics;

namespace Sufficit.Graphics;

/// <summary>Skeleton binding: joints and their inverse bind matrices.</summary>
public sealed class Skin
{
    /// <summary>Optional name.</summary>
    public string? Name { get; set; }
    /// <summary>Joint nodes; vertex joint indices refer to this list.</summary>
    public List<Node> Joints { get; } = [];
    /// <summary>One inverse bind matrix per joint (identity when absent).</summary>
    public Matrix4x4[] InverseBindMatrices { get; set; } = [];
    /// <summary>Optional skeleton root.</summary>
    public Node? Skeleton { get; set; }

    /// <summary>Inverse bind matrix for <paramref name="joint"/>, identity when not provided.</summary>
    public Matrix4x4 InverseBind(int joint) => joint < InverseBindMatrices.Length ? InverseBindMatrices[joint] : Matrix4x4.Identity;

    /// <summary>
    /// Joint matrices in the space of <paramref name="meshNode"/>, following glTF:
    /// <c>inverseBind * jointWorld * inverse(meshWorld)</c> in row-vector order.
    /// </summary>
    public void ComputeJointMatrices(Node? meshNode, Span<Matrix4x4> destination)
    {
        if (destination.Length < Joints.Count) throw new ArgumentException("Destination is smaller than the joint count.", nameof(destination));
        var inverseMesh = Matrix4x4.Identity;
        if (meshNode is not null && !Matrix4x4.Invert(meshNode.WorldMatrix, out inverseMesh)) inverseMesh = Matrix4x4.Identity;
        for (var i = 0; i < Joints.Count; i++) destination[i] = InverseBind(i) * Joints[i].WorldMatrix * inverseMesh;
    }

    /// <summary>CPU skinning of one primitive into <paramref name="positions"/> (and optional <paramref name="normals"/>).</summary>
    public static void Deform(MeshPrimitive primitive, ReadOnlySpan<Matrix4x4> joints, Span<Vector3> positions, Span<Vector3> normals = default)
    {
        if (primitive.Joints is null || primitive.Weights is null) throw new InvalidOperationException("Primitive has no skin attributes.");
        for (var v = 0; v < primitive.VertexCount; v++)
        {
            var w = primitive.Weights[v];
            var j = primitive.Joints[v];
            var m = joints[j.J0] * w.X + joints[j.J1] * w.Y + joints[j.J2] * w.Z + joints[j.J3] * w.W;
            positions[v] = Vector3.Transform(primitive.Positions[v], m);
            if (!normals.IsEmpty && primitive.Normals is not null)
            {
                var n = Vector3.TransformNormal(primitive.Normals[v], m);
                normals[v] = n.LengthSquared() > 1e-20f ? Vector3.Normalize(n) : n;
            }
        }
    }
}
