using System.Numerics;
using System.Runtime.InteropServices;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Builds the fixed vertex layout used by the WGSL shader: position, normal, uv (both sets in one vec4), colour, joints,
/// weights and tangent as separate float streams, filling defaults so one pipeline layout serves every primitive.
/// A missing tangent is all zeros: the shader then builds its frame from screen derivatives.
/// </summary>
internal static class VertexStreams
{
    /// <summary>Bytes of the streams and indices built by <see cref="Build"/> (upload metrics).</summary>
    internal static long Bytes((byte[] Positions, byte[] Normals, byte[] Uvs, byte[] Colors, byte[] Joints, byte[] Weights, byte[] Tangents, byte[] Indices, int IndexCount) s) =>
        (long)s.Positions.Length + s.Normals.Length + s.Uvs.Length + s.Colors.Length + s.Joints.Length + s.Weights.Length + s.Tangents.Length + s.Indices.Length;

    /// <param name="p">The primitive.</param>
    /// <param name="expand">
    /// Give every triangle corner its own vertex, in index order (indices 0, 1, 2, ...), so the shader knows each vertex's
    /// corner from its index (<see cref="DebugView.Wireframe"/>). Only triangle topologies are expanded.
    /// </param>
    internal static (byte[] Positions, byte[] Normals, byte[] Uvs, byte[] Colors, byte[] Joints, byte[] Weights, byte[] Tangents, byte[] Indices, int IndexCount)
        Build(MeshPrimitive p, bool expand = false)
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
        var uvs = new Vector4[count];
        var uv0 = p.TexCoords.Count > 0 ? p.TexCoords[0] : null;
        var uv1 = p.TexCoords.Count > 1 ? p.TexCoords[1] : null;
        for (var i = 0; i < count; i++)
        {
            var a = uv0 is not null && i < uv0.Length ? uv0[i] : Vector2.Zero;
            var b = uv1 is not null && i < uv1.Length ? uv1[i] : a;
            uvs[i] = new Vector4(a, b.X, b.Y);
        }
        var tangents = p.Tangents is { } t && t.Length == count ? t : new Vector4[count];
        var colors = p.Colors ?? Enumerable.Repeat(Vector4.One, count).ToArray();
        var joints = p.Joints?.Select(j => new Vector4(j.J0, j.J1, j.J2, j.J3)).ToArray() ?? new Vector4[count];
        var weights = p.Weights ?? Enumerable.Repeat(new Vector4(1, 0, 0, 0), count).ToArray();
        var indices = TriangleIndices(p);
        if (expand && Expands(p))
        {
            var corners = Enumerable.Range(0, indices.Length).Select(i => (uint)i).ToArray();
            return (Bytes(Gather(p.Positions, indices)), Bytes(Gather(normals, indices)), Bytes(Gather(uvs, indices)), Bytes(Gather(colors, indices)),
                Bytes(Gather(joints, indices)), Bytes(Gather(weights, indices)), Bytes(Gather(tangents, indices)), Bytes(corners), corners.Length);
        }
        // WebGPU index buffers must be a multiple of four bytes; uint32 always is.
        return (Bytes(p.Positions), Bytes(normals), Bytes(uvs), Bytes(colors), Bytes(joints), Bytes(weights), Bytes(tangents), Bytes(indices), indices.Length);
    }

    /// <summary>The index list as uploaded: strips and fans as triangle lists, and 0..n-1 for unindexed primitives.</summary>
    internal static uint[] TriangleIndices(MeshPrimitive p) => p.Topology is PrimitiveTopology.TriangleStrip or PrimitiveTopology.TriangleFan
        ? p.GetTriangleIndices()
        : p.Indices ?? Enumerable.Range(0, p.VertexCount).Select(i => (uint)i).ToArray();

    /// <summary>True for the topologies <see cref="Build"/> expands (triangles, strips and fans).</summary>
    internal static bool Expands(MeshPrimitive p) => p.Topology is PrimitiveTopology.Triangles or PrimitiveTopology.TriangleStrip or PrimitiveTopology.TriangleFan;

    private static T[] Gather<T>(T[] values, uint[] indices) where T : unmanaged
    {
        var result = new T[indices.Length];
        for (var i = 0; i < indices.Length; i++) result[i] = indices[i] < values.Length ? values[indices[i]] : default;
        return result;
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
