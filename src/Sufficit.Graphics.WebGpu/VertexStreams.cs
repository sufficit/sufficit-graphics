using System.Numerics;
using System.Runtime.InteropServices;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Builds the fixed vertex layout used by the WGSL shader: position, normal, uv, colour, joints, weights
/// as separate float streams, filling defaults so one pipeline layout serves every primitive.
/// </summary>
internal static class VertexStreams
{
    internal static (byte[] Positions, byte[] Normals, byte[] Uvs, byte[] Colors, byte[] Joints, byte[] Weights, byte[] Indices, int IndexCount) Build(MeshPrimitive p)
    {
        var count = p.VertexCount;
        var normals = p.Normals;
        if (normals is null && p.Topology is PrimitiveTopology.Triangles or PrimitiveTopology.TriangleStrip or PrimitiveTopology.TriangleFan)
        {
            var copy = new MeshPrimitive { Positions = p.Positions, Indices = p.Indices, Topology = p.Topology };
            copy.ComputeNormals();
            normals = copy.Normals;
        }
        normals ??= Enumerable.Repeat(Vector3.UnitY, count).ToArray();
        var uvs = p.TexCoords.Count > 0 ? p.TexCoords[0] : new Vector2[count];
        var colors = p.Colors ?? Enumerable.Repeat(Vector4.One, count).ToArray();
        var joints = p.Joints?.Select(j => new Vector4(j.J0, j.J1, j.J2, j.J3)).ToArray() ?? new Vector4[count];
        var weights = p.Weights ?? Enumerable.Repeat(new Vector4(1, 0, 0, 0), count).ToArray();
        var indices = p.Topology is PrimitiveTopology.TriangleStrip or PrimitiveTopology.TriangleFan
            ? p.GetTriangleIndices()
            : p.Indices ?? Enumerable.Range(0, count).Select(i => (uint)i).ToArray();
        // WebGPU index buffers must be a multiple of four bytes; uint32 always is.
        return (Bytes(p.Positions), Bytes(normals), Bytes(uvs), Bytes(colors), Bytes(joints), Bytes(weights), Bytes(indices), indices.Length);
    }

    /// <summary>GPU topology for a primitive after strip/fan expansion.</summary>
    internal static string Topology(PrimitiveTopology topology) => topology switch
    {
        PrimitiveTopology.Points => "point-list",
        PrimitiveTopology.Lines or PrimitiveTopology.LineLoop => "line-list",
        PrimitiveTopology.LineStrip => "line-strip",
        _ => "triangle-list"
    };

    private static byte[] Bytes<T>(T[] values) where T : unmanaged => MemoryMarshal.AsBytes(values.AsSpan()).ToArray();
}
