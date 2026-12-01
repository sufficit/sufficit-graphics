using System.Numerics;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics;

public sealed partial class Scene
{
    /// <summary>
    /// Closest visible triangle along <paramref name="ray"/>, or null. Each primitive is rejected by its bounds first.
    /// Skinned meshes are tested in their current pose (deformed on the CPU; a crowd instance in its own palette,
    /// <see cref="NodeInstances.Poses"/>); morph targets are ignored. Hidden instances are skipped. Back faces are
    /// skipped unless the material is double sided, as when drawing. Each instance of a node with
    /// <see cref="Node.Instances"/> is tested; <see cref="RayHit.Instance"/> names the one that was hit.
    /// </summary>
    /// <param name="ray">World-space ray; the direction does not need to be normalised.</param>
    /// <param name="maxDistance">Farthest distance accepted, in world units.</param>
    /// <param name="filter">Nodes to consider; null accepts every visible mesh node.</param>
    public RayHit? Raycast(Ray ray, float maxDistance = float.PositiveInfinity, Func<Node, bool>? filter = null)
    {
        var length = ray.Direction.Length();
        if (!(length > 0) || float.IsInfinity(length)) return null;
        ray = new Ray(ray.Origin, ray.Direction / length);
        RayHit? best = null;
        foreach (var root in Nodes) Raycast(root, ray, ref maxDistance, filter, ref best);
        return best;
    }

    private static void Raycast(Node node, Ray ray, ref float limit, Func<Node, bool>? filter, ref RayHit? best)
    {
        // Hidden nodes hide their descendants too.
        if (!node.Visible) return;
        if (node.Mesh is { } mesh && (filter is null || filter(node)))
        {
            var nodeWorld = node.WorldMatrix;
            if (node.Instances is { } instances)
            {
                for (var i = 0; i < instances.Count; i++)
                    if (instances.IsVisible(i)) RaycastMesh(node, mesh, i, instances.Matrix(i) * nodeWorld, ray, ref limit, ref best);
            }
            else RaycastMesh(node, mesh, -1, nodeWorld, ray, ref limit, ref best);
        }
        foreach (var child in node.Children) Raycast(child, ray, ref limit, filter, ref best);
    }

    private static void RaycastMesh(Node node, Mesh mesh, int instance, Matrix4x4 world, Ray ray, ref float limit, ref RayHit? best)
    {
        if (!Matrix4x4.Invert(world, out var inverse)) return;
        var local = ray.Transform(inverse);
        // The side is judged in local space, so a mirrored node keeps its outer faces in front (glTF flips the
        // winding of nodes with a negative determinant for the same reason).
        Matrix4x4[]? joints = null;
        foreach (var primitive in mesh.Primitives)
        {
            if (primitive.Topology is not (PrimitiveTopology.Triangles or PrimitiveTopology.TriangleStrip or PrimitiveTopology.TriangleFan)) continue;
            var positions = primitive.Positions;
            if (node.Skin is { Joints.Count: > 0 } skin && primitive.Joints is not null && primitive.Weights is not null)
            {
                // A crowd's instance has its own palette (NodeInstances.Poses); otherwise the skin's joint nodes pose it.
                if (joints is null)
                {
                    joints = new Matrix4x4[skin.Joints.Count];
                    if (instance >= 0 && node.Instances?.Poses is { } poses && poses.JointCount == joints.Length) poses.Palette(instance).CopyTo(joints);
                    else skin.ComputeJointMatrices(node, joints);
                }
                Skin.Deform(primitive, joints, positions = new Vector3[primitive.VertexCount]);
            }
            if (!local.Intersects(BoundingBox.FromPoints(positions), out var entry) || entry > limit) continue;
            var indices = primitive.GetTriangleIndices();
            var twoSided = primitive.Material?.DoubleSided ?? false;
            for (var i = 0; i + 2 < indices.Length; i += 3)
            {
                var (a, b, c) = (positions[indices[i]], positions[indices[i + 1]], positions[indices[i + 2]]);
                if (!local.Intersects(a, b, c, out var distance, out var front) || distance > limit) continue;
                if (!twoSided && !front) continue;
                limit = distance;
                var normal = Vector3.Normalize(Vector3.Cross(Vector3.Transform(b, world) - Vector3.Transform(a, world),
                    Vector3.Transform(c, world) - Vector3.Transform(a, world)));
                if (Vector3.Dot(normal, ray.Direction) > 0) normal = -normal;
                best = new RayHit(node, primitive, i / 3, distance, ray.At(distance), normal, instance);
            }
        }
    }
}
