using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Sufficit.Graphics.Formats.Gltf;
using Sufficit.Graphics.Formats.Gltf.Draco;

namespace Sufficit.Graphics.Tests;

// Unit tests of the Draco decoder that need no downloads: small meshes encoded by the reference encoder
// (tests/samples/draco-synthetic.py) cover edgebreaker and sequential connectivity, metadata, the degree traversal,
// parallelogram, constrained multi-parallelogram, texture coordinate and geometric normal predictions.
public class DracoSyntheticTests
{
    // Unique ids written by the encoder for the grid: colour, texture coordinates, normal, position.
    private const int ColorId = 0, TexCoordId = 1, NormalId = 2, PositionId = 3;
    private const int N = 6;

    public static TheoryData<string, string> Cases() => new()
    {
        { DracoSyntheticData.GridEdgebreaker, DracoSyntheticData.GridEdgebreakerDigest },
        { DracoSyntheticData.GridMetadata, DracoSyntheticData.GridMetadataDigest },
        { DracoSyntheticData.GridSequential, DracoSyntheticData.GridSequentialDigest },
        { DracoSyntheticData.CubeDegreeTraversal, DracoSyntheticData.CubeDegreeTraversalDigest },
        { DracoSyntheticData.CubeEdgebreaker, DracoSyntheticData.CubeEdgebreakerDigest }
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void DecodesLikeTheReferenceDecoder(string data, string digest)
    {
        var mesh = DracoDecoder.DecodeMesh(Convert.FromBase64String(data));
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(MemoryMarshal.AsBytes(mesh.Indices.AsSpan()));
        foreach (var id in mesh.Attributes.Keys.Order()) hash.AppendData(MemoryMarshal.AsBytes(mesh.Attributes[id].Values.AsSpan()));
        Assert.Equal(digest, Convert.ToHexStringLower(hash.GetHashAndReset()));
    }

    [Theory]
    [InlineData(nameof(DracoSyntheticData.GridEdgebreaker))]
    [InlineData(nameof(DracoSyntheticData.GridMetadata))]
    [InlineData(nameof(DracoSyntheticData.GridSequential))]
    public void GridMatchesTheEncodedGeometry(string name)
    {
        var data = (string)typeof(DracoSyntheticData).GetField(name)!.GetValue(null)!;
        var mesh = DracoDecoder.DecodeMesh(Convert.FromBase64String(data));
        Assert.Equal(2 * N * N * 3, mesh.Indices.Length);
        Assert.True(mesh.VertexCount >= (N + 1) * (N + 1));
        var decoded = ToPrimitive(mesh);
        var match = GeometryMatch.Compare(Grid(out var colors), decoded, 1f / (1 << 12));
        Assert.True(match.MaxPositionError < 1e-3f, match.ToString());
        Assert.True(match.MinNormalDot > .999f, match.ToString());
        Assert.True(match.MaxTexCoordError < 1e-3f, match.ToString());
        Assert.Equal(0, match.MissingTriangles + match.FlippedTriangles);

        // Colours are integers: exact, and flagged as such so the glTF reader can normalise them.
        var color = mesh.Attributes[ColorId];
        Assert.True(color.IsInteger);
        for (var v = 0; v < mesh.VertexCount; v++)
        {
            var p = decoded.Positions[v];
            var expected = colors[(int)MathF.Round(p.X * N) * (N + 1) + (int)MathF.Round(p.Z * N)];
            Assert.Equal(expected, new Vector3(color.Values[3 * v], color.Values[3 * v + 1], color.Values[3 * v + 2]));
        }
    }

    [Fact]
    public void ClosedCubeKeepsItsTwelveOutwardTriangles()
    {
        var mesh = DracoDecoder.DecodeMesh(Convert.FromBase64String(DracoSyntheticData.CubeDegreeTraversal));
        Assert.Equal(36, mesh.Indices.Length);
        Assert.Equal(8, mesh.VertexCount);
        var p = mesh.Attributes[0].Values;
        Vector3 At(uint i) => new(p[3 * i], p[3 * i + 1], p[3 * i + 2]);
        var center = new Vector3(.5f);
        for (var t = 0; t < 36; t += 3)
        {
            var (a, b, c) = (At(mesh.Indices[t]), At(mesh.Indices[t + 1]), At(mesh.Indices[t + 2]));
            Assert.True(Vector3.Dot(Vector3.Cross(b - a, c - a), (a + b + c) / 3 - center) > 0, "triangle faces inwards");
        }
    }

    [Fact]
    public void PointCloudsAndOtherDataAreRejectedWithDracoException()
    {
        Assert.Contains("point clouds", Assert.Throws<DracoException>(() => DracoDecoder.DecodeMesh(Convert.FromBase64String(DracoSyntheticData.PointCloud))).Message);
        Assert.Throws<DracoException>(() => DracoDecoder.DecodeMesh("not draco"u8));
        var older = Convert.FromBase64String(DracoSyntheticData.CubeEdgebreaker);
        older[6] = 1; // Bitstream 2.1.
        Assert.Contains("2.1", Assert.Throws<DracoException>(() => DracoDecoder.DecodeMesh(older)).Message);
    }

    [Fact]
    public void CorruptedDataOnlyRaisesDracoException()
    {
        var original = Convert.FromBase64String(DracoSyntheticData.GridEdgebreaker);
        for (var length = 0; length < original.Length; length += 7)
            AssertDecodesOrRejects(original.AsSpan(0, length).ToArray());
        var random = new Random(1234);
        for (var i = 0; i < 300; i++)
        {
            var copy = (byte[])original.Clone();
            for (var flips = 0; flips < 3; flips++) copy[random.Next(11, copy.Length)] ^= (byte)(1 << random.Next(8));
            AssertDecodesOrRejects(copy);
        }

        static void AssertDecodesOrRejects(byte[] data)
        {
            try
            {
                DracoDecoder.DecodeMesh(data);
            }
            catch (DracoException)
            {
            }
        }
    }

    [Fact]
    public void GltfReaderDecodesDracoPrimitivesAndExplainsAMissingDecoder()
    {
        var gltf = DracoGltf(Convert.FromBase64String(DracoSyntheticData.GridEdgebreaker));
        var error = Assert.Throws<GltfException>(() => GltfReader.Read(gltf));
        Assert.Contains("Sufficit.Graphics.Formats.Gltf.Draco", error.Message);

        var scene = GltfReader.Read(gltf, new GltfReadOptions().UseDraco());
        var primitive = scene.Meshes[0].Primitives[0];
        Assert.Equal(2 * N * N * 3, primitive.Indices!.Length);
        Assert.NotNull(primitive.Normals);
        Assert.Single(primitive.TexCoords);
        // The colour accessor is normalised UNSIGNED_BYTE: values arrive in [0, 1].
        Assert.All(primitive.Colors!, c => Assert.InRange(c.X, 0, 1));
        Assert.Contains(primitive.Colors!, c => c.X > .9f);
        Assert.Equal(1, primitive.Colors![0].W);
    }

    private static byte[] DracoGltf(byte[] draco)
    {
        var mesh = DracoDecoder.DecodeMesh(draco);
        var count = mesh.VertexCount;
        var json = $$"""
        {
          "asset": { "version": "2.0" },
          "extensionsUsed": ["KHR_draco_mesh_compression"],
          "extensionsRequired": ["KHR_draco_mesh_compression"],
          "buffers": [{ "byteLength": {{draco.Length}}, "uri": "data:application/octet-stream;base64,{{Convert.ToBase64String(draco)}}" }],
          "bufferViews": [{ "buffer": 0, "byteLength": {{draco.Length}} }],
          "accessors": [
            { "componentType": 5126, "count": {{count}}, "type": "VEC3", "min": [0, -0.2, 0], "max": [1, 0.2, 1] },
            { "componentType": 5126, "count": {{count}}, "type": "VEC3" },
            { "componentType": 5126, "count": {{count}}, "type": "VEC2" },
            { "componentType": 5121, "normalized": true, "count": {{count}}, "type": "VEC3" },
            { "componentType": 5123, "count": {{mesh.Indices.Length}}, "type": "SCALAR" }
          ],
          "meshes": [{ "primitives": [{
            "attributes": { "POSITION": 0, "NORMAL": 1, "TEXCOORD_0": 2, "COLOR_0": 3 }, "indices": 4,
            "extensions": { "KHR_draco_mesh_compression": { "bufferView": 0,
              "attributes": { "POSITION": {{PositionId}}, "NORMAL": {{NormalId}}, "TEXCOORD_0": {{TexCoordId}}, "COLOR_0": {{ColorId}} } } }
          }] }],
          "nodes": [{ "mesh": 0 }],
          "scenes": [{ "nodes": [0] }]
        }
        """;
        return Encoding.UTF8.GetBytes(json);
    }

    private static MeshPrimitive ToPrimitive(DracoDecodedMesh mesh)
    {
        Vector3[] V3(int id) => Enumerable.Range(0, mesh.VertexCount).Select(i => new Vector3(
            mesh.Attributes[id].Values[3 * i], mesh.Attributes[id].Values[3 * i + 1], mesh.Attributes[id].Values[3 * i + 2])).ToArray();
        var primitive = new MeshPrimitive { Positions = V3(PositionId), Normals = V3(NormalId), Indices = mesh.Indices };
        var uv = mesh.Attributes[TexCoordId].Values;
        primitive.TexCoords.Add(Enumerable.Range(0, mesh.VertexCount).Select(i => new Vector2(uv[2 * i], uv[2 * i + 1])).ToArray());
        return primitive;
    }

    /// <summary>The grid of tests/samples/draco-synthetic.py: a wave over the unit square with analytic normals.</summary>
    private static MeshPrimitive Grid(out Vector3[] colors)
    {
        var positions = new List<Vector3>();
        var normals = new List<Vector3>();
        var uvs = new List<Vector2>();
        var colorList = new List<Vector3>();
        for (var i = 0; i <= N; i++)
            for (var j = 0; j <= N; j++)
            {
                double x = (double)i / N, z = (double)j / N;
                var y = .1 * Math.Sin(3 * x) * Math.Cos(2 * z);
                var dx = .3 * Math.Cos(3 * x) * Math.Cos(2 * z);
                var dz = -.2 * Math.Sin(3 * x) * Math.Sin(2 * z);
                positions.Add(new Vector3((float)x, (float)y, (float)z));
                normals.Add(Vector3.Normalize(new Vector3((float)-dx, 1, (float)-dz)));
                uvs.Add(new Vector2((float)x, (float)z));
                colorList.Add(new Vector3(i * 40, j * 40, 128));
            }
        var indices = new List<uint>();
        for (var i = 0; i < N; i++)
            for (var j = 0; j < N; j++)
            {
                uint a = (uint)(i * (N + 1) + j), b = (uint)((i + 1) * (N + 1) + j), c = b + 1, d = a + 1;
                indices.AddRange([a, b, c, a, c, d]);
            }
        colors = [.. colorList];
        var primitive = new MeshPrimitive { Positions = [.. positions], Normals = [.. normals], Indices = [.. indices] };
        primitive.TexCoords.Add([.. uvs]);
        return primitive;
    }
}
