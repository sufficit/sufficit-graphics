using System.Numerics;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics;

public sealed partial class Scene
{
    /// <summary>
    /// True when a visible, opaque triangle lies on the segment from <paramref name="from"/> to <paramref name="to"/>,
    /// ending <paramref name="margin"/> world units before <paramref name="to"/> (so the surface an anchor sits on does
    /// not hide it). An any-hit query that allocates nothing: it stops at the first triangle. Back faces of single-sided
    /// materials are skipped, as when drawing; blended and transmissive materials do not occlude; skinned meshes are
    /// tested in their bind pose and morph targets are ignored (unlike <see cref="Raycast(Ray, float, Func{Node, bool})"/>);
    /// every instance of a node with <see cref="Node.Instances"/> occludes.
    /// </summary>
    /// <param name="from">Start of the segment, usually the camera.</param>
    /// <param name="to">End of the segment, usually an annotation anchor.</param>
    /// <param name="margin">Length at the end of the segment that is not tested, in world units.</param>
    /// <param name="bounds">
    /// Local bounds of a primitive, to reject it before its triangles. Pass a cache when testing often; null computes
    /// them from the positions on every call.
    /// </param>
    public bool IsOccluded(Vector3 from, Vector3 to, float margin = 0, Func<MeshPrimitive, BoundingBox>? bounds = null)
    {
        var length = Vector3.Distance(from, to);
        if (!(length > margin) || float.IsInfinity(length)) return false;
        // Distances along the segment's direction (unnormalised) are fractions of its length.
        var limit = 1 - margin / length;
        foreach (var root in Nodes)
            if (OccludedUnder(root, Matrix4x4.Identity, from, to - from, limit, bounds)) return true;
        return false;
    }

    private static bool OccludedUnder(Node node, Matrix4x4 parent, Vector3 origin, Vector3 direction, float limit,
        Func<MeshPrimitive, BoundingBox>? bounds)
    {
        if (!node.Visible) return false;
        var world = node.LocalMatrix * parent;
        if (node.Mesh is { } mesh)
        {
            if (node.Instances is { } instances)
            {
                for (var i = 0; i < instances.Count; i++)
                    if (instances.IsVisible(i) && MeshOccludes(mesh, instances.Matrix(i) * world, origin, direction, limit, bounds)) return true;
            }
            else if (MeshOccludes(mesh, world, origin, direction, limit, bounds)) return true;
        }
        var children = node.Children;
        for (var i = 0; i < children.Count; i++)
            if (OccludedUnder(children[i], world, origin, direction, limit, bounds)) return true;
        return false;
    }

    private static bool MeshOccludes(Mesh mesh, Matrix4x4 world, Vector3 origin, Vector3 direction, float limit,
        Func<MeshPrimitive, BoundingBox>? bounds)
    {
        if (!Matrix4x4.Invert(world, out var inverse)) return false;
        var local = new Ray(origin, direction).Transform(inverse);
        foreach (var primitive in mesh.Primitives)
            if (Occludes(primitive, local, limit, bounds)) return true;
        return false;
    }

    private static bool Occludes(MeshPrimitive primitive, Ray ray, float limit, Func<MeshPrimitive, BoundingBox>? bounds)
    {
        var material = primitive.Material;
        if (material is { AlphaMode: AlphaMode.Blend } || material?.TransmissionFactor > 0) return false;
        var triangles = TriangleCount(primitive);
        if (triangles == 0) return false;
        var box = bounds?.Invoke(primitive) ?? BoundingBox.FromPoints(primitive.Positions);
        if (!ray.Intersects(box, out var entry) || entry > limit) return false;
        var (positions, twoSided) = (primitive.Positions, material?.DoubleSided ?? false);
        for (var t = 0; t < triangles; t++)
        {
            Corners(primitive, t, out var a, out var b, out var c);
            if (ray.Intersects(positions[a], positions[b], positions[c], out var distance, out var front) && distance < limit && (twoSided || front))
                return true;
        }
        return false;
    }

    private static int TriangleCount(MeshPrimitive primitive)
    {
        var count = primitive.Indices?.Length ?? primitive.Positions.Length;
        return primitive.Topology switch
        {
            PrimitiveTopology.Triangles => count / 3,
            PrimitiveTopology.TriangleStrip or PrimitiveTopology.TriangleFan => Math.Max(0, count - 2),
            _ => 0
        };
    }

    // Vertex indices of triangle t, in the winding of MeshPrimitive.GetTriangleIndices.
    private static void Corners(MeshPrimitive primitive, int t, out uint a, out uint b, out uint c)
    {
        var indices = primitive.Indices;
        uint At(int i) => indices is null ? (uint)i : indices[i];
        switch (primitive.Topology)
        {
            case PrimitiveTopology.TriangleStrip:
                (a, b, c) = (t & 1) == 0 ? (At(t), At(t + 1), At(t + 2)) : (At(t + 1), At(t), At(t + 2));
                break;
            case PrimitiveTopology.TriangleFan:
                (a, b, c) = (At(0), At(t + 1), At(t + 2));
                break;
            default:
                (a, b, c) = (At(3 * t), At(3 * t + 1), At(3 * t + 2));
                break;
        }
    }
}
