using System.Numerics;
using System.Runtime.InteropServices;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

public sealed class VertexStreamsLayoutTests
{
    private static T[] Read<T>(byte[] stream) where T : unmanaged => MemoryMarshal.Cast<byte, T>(stream).ToArray();

    [Fact]
    public void MissingStreamsAreFilledWithDefaults()
    {
        var p = new MeshPrimitive { Positions = [Vector3.Zero, Vector3.One], Topology = PrimitiveTopology.Lines };
        var s = VertexStreams.Build(p);
        Assert.Equal(p.Positions, Read<Vector3>(s.Positions));
        Assert.Equal([Vector3.UnitY, Vector3.UnitY], Read<Vector3>(s.Normals));
        Assert.Equal(new Vector4[2], Read<Vector4>(s.Uvs));
        Assert.Equal([Vector4.One, Vector4.One], Read<Vector4>(s.Colors));
        Assert.Equal(new Vector4[2], Read<Vector4>(s.Joints));
        Assert.Equal([Vector4.UnitX, Vector4.UnitX], Read<Vector4>(s.Weights));
        Assert.Equal(new Vector4[2], Read<Vector4>(s.Tangents));
        Assert.Equal([0u, 1u], Read<uint>(s.Indices));
        Assert.Equal(2, s.IndexCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AuthoredStreamsKeepTheirValues(bool expand)
    {
        uint[] order = [2, 0, 1];
        var p = new MeshPrimitive
        {
            Positions = [Vector3.Zero, Vector3.UnitX, Vector3.UnitZ],
            Normals = [Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ],
            Colors = [new(1, 0, 0, 1), new(0, 1, 0, 1), new(0, 0, 1, 1)],
            Joints = [new(1, 2, 3, 4), new(5, 6, 7, 8), new(9, 10, 11, 65535)],
            Weights = [new(0.5f, 0.5f, 0, 0), Vector4.UnitX, Vector4.UnitY],
            Tangents = [new(1, 0, 0, 1), new(0, 1, 0, -1), new(0, 0, 1, 1)],
            Indices = order,
        };
        p.TexCoords.Add([new(0.1f, 0.2f), new(0.3f, 0.4f), new(0.5f, 0.6f)]);
        var s = VertexStreams.Build(p, expand);
        T[] Expected<T>(T[] values) => expand ? Array.ConvertAll(order, i => values[i]) : values;
        Assert.Equal(Expected(p.Positions), Read<Vector3>(s.Positions));
        Assert.Equal(Expected(p.Normals!), Read<Vector3>(s.Normals));
        Assert.Equal(Expected<Vector4>([new(0.1f, 0.2f, 0.1f, 0.2f), new(0.3f, 0.4f, 0.3f, 0.4f), new(0.5f, 0.6f, 0.5f, 0.6f)]), Read<Vector4>(s.Uvs));
        Assert.Equal(Expected(p.Colors!), Read<Vector4>(s.Colors));
        Assert.Equal(Expected<Vector4>([new(1, 2, 3, 4), new(5, 6, 7, 8), new(9, 10, 11, 65535)]), Read<Vector4>(s.Joints));
        Assert.Equal(Expected(p.Weights!), Read<Vector4>(s.Weights));
        Assert.Equal(Expected(p.Tangents!), Read<Vector4>(s.Tangents));
        Assert.Equal(expand ? [0u, 1u, 2u] : order, Read<uint>(s.Indices));
    }
}
