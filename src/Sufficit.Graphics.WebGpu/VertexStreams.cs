using System.Numerics;
using System.Runtime.CompilerServices;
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
        // Every stream is written straight into the bytes that are uploaded: meshes stream in while the game runs, and
        // intermediate arrays would be built, copied and collected for each of them.
        var positionBytes = Bytes(p.Positions);
        var normalBytes = normals is null ? Filled(count, Vector3.UnitY) : Bytes(normals);
        var uvBytes = Uvs(p, count);
        var colorBytes = p.Colors is null ? Filled(count, Vector4.One) : Bytes(p.Colors);
        var jointBytes = Joints(p.Joints, count);
        var weightBytes = p.Weights is null ? Filled(count, Vector4.UnitX) : Bytes(p.Weights);
        var tangentBytes = p.Tangents is { } t && t.Length == count ? Bytes(t) : new byte[count * 16];
        var indices = TriangleIndices(p);
        if (expand && Expands(p))
        {
            return (Gather<Vector3>(positionBytes, indices), Gather<Vector3>(normalBytes, indices), Gather<Vector4>(uvBytes, indices),
                Gather<Vector4>(colorBytes, indices), Gather<Vector4>(jointBytes, indices), Gather<Vector4>(weightBytes, indices),
                Gather<Vector4>(tangentBytes, indices), Bytes(Sequence(indices.Length)), indices.Length);
        }
        // WebGPU index buffers must be a multiple of four bytes; uint32 always is.
        return (positionBytes, normalBytes, uvBytes, colorBytes, jointBytes, weightBytes, tangentBytes, Bytes(indices), indices.Length);
    }

    private static byte[] Uvs(MeshPrimitive p, int count)
    {
        var result = new byte[count * 16];
        var target = MemoryMarshal.Cast<byte, Vector4>(result.AsSpan());
        var uv0 = p.TexCoords.Count > 0 ? p.TexCoords[0] : null;
        var uv1 = p.TexCoords.Count > 1 ? p.TexCoords[1] : null;
        for (var i = 0; i < target.Length; i++)
        {
            var a = uv0 is not null && i < uv0.Length ? uv0[i] : Vector2.Zero;
            var b = uv1 is not null && i < uv1.Length ? uv1[i] : a;
            target[i] = new Vector4(a, b.X, b.Y);
        }
        return result;
    }

    private static byte[] Joints(JointIndices[]? joints, int count)
    {
        if (joints is null) return new byte[count * 16];
        var result = new byte[joints.Length * 16];
        var target = MemoryMarshal.Cast<byte, Vector4>(result.AsSpan());
        for (var i = 0; i < target.Length; i++) target[i] = new Vector4(joints[i].J0, joints[i].J1, joints[i].J2, joints[i].J3);
        return result;
    }

    private static byte[] Filled<T>(int count, T value) where T : unmanaged
    {
        var result = new byte[count * Unsafe.SizeOf<T>()];
        MemoryMarshal.Cast<byte, T>(result.AsSpan()).Fill(value);
        return result;
    }

    private static uint[] Sequence(int count)
    {
        var result = new uint[count];
        for (var i = 0; i < result.Length; i++) result[i] = (uint)i;
        return result;
    }

    /// <summary>The index list as uploaded: strips and fans as triangle lists, and 0..n-1 for unindexed primitives.</summary>
    internal static uint[] TriangleIndices(MeshPrimitive p) => p.Topology is PrimitiveTopology.TriangleStrip or PrimitiveTopology.TriangleFan
        ? p.GetTriangleIndices()
        : p.Indices ?? Sequence(p.VertexCount);

    /// <summary>True for the topologies <see cref="Build"/> expands (triangles, strips and fans).</summary>
    internal static bool Expands(MeshPrimitive p) => p.Topology is PrimitiveTopology.Triangles or PrimitiveTopology.TriangleStrip or PrimitiveTopology.TriangleFan;

    private static byte[] Gather<T>(byte[] stream, uint[] indices) where T : unmanaged
    {
        var values = MemoryMarshal.Cast<byte, T>(stream.AsSpan());
        var result = new byte[indices.Length * Unsafe.SizeOf<T>()];
        var target = MemoryMarshal.Cast<byte, T>(result.AsSpan());
        for (var i = 0; i < indices.Length; i++) target[i] = indices[i] < values.Length ? values[(int)indices[i]] : default;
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
