using System.Numerics;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics;

/// <summary>Geometry drawn with one material. Attribute arrays share the same vertex count.</summary>
public sealed partial class MeshPrimitive
{
    /// <summary>Topology of <see cref="Indices"/> (or of the vertex order when not indexed).</summary>
    public PrimitiveTopology Topology { get; set; } = PrimitiveTopology.Triangles;
    /// <summary>Vertex positions.</summary>
    public Vector3[] Positions { get; set; } = [];
    /// <summary>Unit normals.</summary>
    public Vector3[]? Normals { get; set; }
    /// <summary>Tangents; W is the bitangent sign.</summary>
    public Vector4[]? Tangents { get; set; }
    /// <summary>UV sets (TEXCOORD_0, TEXCOORD_1, ...).</summary>
    public List<Vector2[]> TexCoords { get; } = [];
    /// <summary>Linear RGBA vertex colours.</summary>
    public Vector4[]? Colors { get; set; }
    /// <summary>Skin joint indices (first influence set).</summary>
    public JointIndices[]? Joints { get; set; }
    /// <summary>Skin weights matching <see cref="Joints"/>.</summary>
    public Vector4[]? Weights { get; set; }
    /// <summary>Optional indices.</summary>
    public uint[]? Indices { get; set; }
    /// <summary>Material; null means the backend default.</summary>
    public Material? Material { get; set; }
    /// <summary>Morph targets.</summary>
    public List<MorphTarget> Targets { get; } = [];

    /// <summary>Number of vertices.</summary>
    public int VertexCount => Positions.Length;

    /// <summary>Local-space bounds of the positions.</summary>
    public BoundingBox Bounds => BoundingBox.FromPoints(Positions);

    /// <summary>Returns triangle-list indices for triangle topologies (strips and fans are expanded).</summary>
    public uint[] GetTriangleIndices()
    {
        var count = Indices?.Length ?? Positions.Length;
        uint At(int i) => Indices is null ? (uint)i : Indices[i];
        var result = new List<uint>(Math.Max(0, count));
        switch (Topology)
        {
            case PrimitiveTopology.Triangles:
                for (var i = 0; i + 2 < count; i += 3) { result.Add(At(i)); result.Add(At(i + 1)); result.Add(At(i + 2)); }
                break;
            case PrimitiveTopology.TriangleStrip:
                for (var i = 0; i + 2 < count; i++)
                {
                    if ((i & 1) == 0) { result.Add(At(i)); result.Add(At(i + 1)); }
                    else { result.Add(At(i + 1)); result.Add(At(i)); }
                    result.Add(At(i + 2));
                }
                break;
            case PrimitiveTopology.TriangleFan:
                for (var i = 1; i + 1 < count; i++) { result.Add(At(0)); result.Add(At(i)); result.Add(At(i + 1)); }
                break;
            default:
                throw new InvalidOperationException($"{Topology} is not a triangle topology.");
        }
        return [.. result];
    }

    /// <summary>Computes area-weighted smooth normals from the triangles.</summary>
    public void ComputeNormals()
    {
        var normals = new Vector3[Positions.Length];
        var indices = GetTriangleIndices();
        for (var i = 0; i + 2 < indices.Length; i += 3)
        {
            var (a, b, c) = (indices[i], indices[i + 1], indices[i + 2]);
            var face = Vector3.Cross(Positions[b] - Positions[a], Positions[c] - Positions[a]);
            normals[a] += face; normals[b] += face; normals[c] += face;
        }
        for (var i = 0; i < normals.Length; i++)
            normals[i] = normals[i].LengthSquared() > 1e-20f ? Vector3.Normalize(normals[i]) : Vector3.UnitY;
        Normals = normals;
    }

    /// <summary>Converts strips and fans to a triangle list in place.</summary>
    public void ConvertToTriangleList()
    {
        if (Topology == PrimitiveTopology.Triangles) return;
        Indices = GetTriangleIndices();
        Topology = PrimitiveTopology.Triangles;
    }
}
