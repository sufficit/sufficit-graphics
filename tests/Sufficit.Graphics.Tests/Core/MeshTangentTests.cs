using System.Numerics;
using System.Text;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Formats.Gltf;

namespace Sufficit.Graphics.Tests;

// M9: normal-mapped glTF primitives without TANGENT get tangents on load (the glTF specification asks for MikkTSpace);
// the screen-derivative frame they replaced cost DamagedHelmet 1.9 dB against the Cycles reference.
public class MeshTangentTests
{
    // A quad in the XY plane facing +Z; glTF V grows downwards, so V decreases with +Y.
    private static MeshPrimitive Quad(bool mirrored)
    {
        var primitive = new MeshPrimitive
        {
            Positions = [new(0, 0, 0), new(1, 0, 0), new(1, 1, 0), new(0, 1, 0)],
            Normals = [Vector3.UnitZ, Vector3.UnitZ, Vector3.UnitZ, Vector3.UnitZ],
            Indices = [0, 1, 2, 0, 2, 3]
        };
        float u(float x) => mirrored ? 1 - x : x;
        primitive.TexCoords.Add([new(u(0), 1), new(u(1), 1), new(u(1), 0), new(u(0), 0)]);
        return primitive;
    }

    [Fact]
    public void TangentsFollowUAndTheBitangentPointsUpTheImage()
    {
        var quad = Quad(mirrored: false);
        Assert.True(quad.ComputeTangents());
        foreach (var t in quad.Tangents!)
        {
            Assert.Equal(1, t.X, 5);
            Assert.Equal(1, t.W); // cross(N, T) * W = +Y, towards decreasing V
        }
    }

    [Fact]
    public void MirroredUvsFlipTheSign()
    {
        var quad = Quad(mirrored: true);
        Assert.True(quad.ComputeTangents());
        foreach (var t in quad.Tangents!)
        {
            Assert.Equal(-1, t.X, 5);
            Assert.Equal(-1, t.W); // cross(N, -X) * -1 = +Y still
        }
    }

    [Fact]
    public void NothingWithoutNormalsOrUvs()
    {
        var quad = Quad(mirrored: false);
        Assert.False(quad.ComputeTangents(texCoord: 1));
        quad.Normals = null;
        Assert.False(quad.ComputeTangents());
        Assert.Null(quad.Tangents);
    }

    [Fact]
    public void TheReaderComputesMissingTangentsForNormalMaps()
    {
        var bytes = Encoding.UTF8.GetBytes(Json());
        var primitive = GltfReader.Read(bytes, new GltfReadOptions { SkipImages = true }).Nodes[0].Mesh!.Primitives[0];
        Assert.NotNull(primitive.Tangents);
        Assert.Equal(new Vector4(1, 0, 0, 1), primitive.Tangents![0]);
        var off = GltfReader.Read(bytes, new GltfReadOptions { SkipImages = true, GenerateMissingTangents = false });
        Assert.Null(off.Nodes[0].Mesh!.Primitives[0].Tangents);
        Assert.Contains("screen derivatives", off.LoadNotes.Single(n => n.Kind == AssetNoteKind.DerivedTangents).Message);
    }

    // One triangle with positions, normals and UVs, and a normal map whose image is never decoded.
    private static string Json()
    {
        float[] values = [0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 1, 0, 0, 1, 0, 1, 1, 1, 0, 0];
        var data = new byte[values.Length * 4];
        Buffer.BlockCopy(values, 0, data, 0, data.Length);
        return $$"""
            {
              "asset": { "version": "2.0" },
              "buffers": [{ "byteLength": {{data.Length}}, "uri": "data:application/octet-stream;base64,{{Convert.ToBase64String(data)}}" }],
              "bufferViews": [{ "buffer": 0, "byteOffset": 0, "byteLength": 36 }, { "buffer": 0, "byteOffset": 36, "byteLength": 36 },
                { "buffer": 0, "byteOffset": 72, "byteLength": 24 }],
              "accessors": [
                { "bufferView": 0, "componentType": 5126, "count": 3, "type": "VEC3", "min": [0, 0, 0], "max": [1, 1, 0] },
                { "bufferView": 1, "componentType": 5126, "count": 3, "type": "VEC3" },
                { "bufferView": 2, "componentType": 5126, "count": 3, "type": "VEC2" }],
              "images": [{ "uri": "normal.png", "mimeType": "image/png" }],
              "textures": [{ "source": 0 }],
              "materials": [{ "normalTexture": { "index": 0 } }],
              "meshes": [{ "primitives": [{ "attributes": { "POSITION": 0, "NORMAL": 1, "TEXCOORD_0": 2 }, "material": 0 }] }],
              "nodes": [{ "mesh": 0 }],
              "scenes": [{ "nodes": [0] }]
            }
            """;
    }
}
