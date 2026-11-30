using System.Text;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Formats.Gltf;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

// C18 T12: the reader notes ignored and required extensions, derived normals and tangents and KTX2 images; renderers
// report them as diagnostics.
public class GltfLoadNoteTests
{
    // One triangle without normals or tangents, with a normal map and a KTX2 image, using an extension nobody implements.
    private static Scene Read()
    {
        var data = new byte[60];
        float[] values = [0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 1];
        Buffer.BlockCopy(values, 0, data, 0, 60);
        var json = $$"""
            {
              "asset": { "version": "2.0" },
              "extensionsUsed": ["EXT_imaginary_feature", "KHR_texture_transform", "KHR_texture_basisu"],
              "extensionsRequired": ["KHR_texture_transform"],
              "buffers": [{ "byteLength": 60, "uri": "data:application/octet-stream;base64,{{Convert.ToBase64String(data)}}" }],
              "bufferViews": [{ "buffer": 0, "byteOffset": 0, "byteLength": 36 }, { "buffer": 0, "byteOffset": 36, "byteLength": 24 }],
              "accessors": [
                { "bufferView": 0, "componentType": 5126, "count": 3, "type": "VEC3", "min": [0, 0, 0], "max": [1, 1, 0] },
                { "bufferView": 1, "componentType": 5126, "count": 3, "type": "VEC2" }],
              "images": [{ "uri": "normal.ktx2", "mimeType": "image/ktx2" }],
              "textures": [{ "source": 0 }],
              "materials": [{ "normalTexture": { "index": 0 } }],
              "meshes": [{ "primitives": [{ "attributes": { "POSITION": 0, "TEXCOORD_0": 1 }, "material": 0 }] }],
              "nodes": [{ "mesh": 0 }],
              "scenes": [{ "nodes": [0] }]
            }
            """;
        return GltfReader.Read(Encoding.UTF8.GetBytes(json), new GltfReadOptions { ResolveUri = _ => [0xAB, 0x4B, 0x54, 0x58] });
    }

    [Fact]
    public void TheReaderNotesWhatItIgnoredRequiredAndDerived()
    {
        var notes = Read().LoadNotes;
        Assert.Equal([AssetNoteKind.IgnoredExtension, AssetNoteKind.RequiredExtension, AssetNoteKind.DerivedNormals, AssetNoteKind.DerivedTangents,
            AssetNoteKind.Ktx2Textures], notes.Select(n => n.Kind));
        Assert.Equal("EXT_imaginary_feature", notes[0].Subject);
        Assert.Equal("KHR_texture_transform", notes[1].Subject);
        Assert.Contains("UseKtx2()", notes[4].Message);
    }

    [Fact]
    public void RenderersReportNotesWithCodes()
    {
        var scene = Read();
        var diagnostics = AssetDiagnostics.From(scene, WebGpuDiagnosticSource.Browser).ToList();
        Assert.Equal(WebGpuDiagnosticCode.UnsupportedExtension, diagnostics[0].Code);
        Assert.Equal(WebGpuDiagnosticSeverity.Warning, diagnostics[0].Severity);
        Assert.All(diagnostics.Skip(1), d => Assert.Equal((WebGpuDiagnosticCode.AssetInfo, WebGpuDiagnosticSeverity.Info), (d.Code, d.Severity)));
        var ktx2 = AssetDiagnostics.MissingKtx2(scene, hasTranscoder: false, WebGpuDiagnosticSource.Native);
        Assert.Equal(WebGpuDiagnosticCode.Ktx2Unavailable, ktx2!.Code);
        Assert.Contains("Sufficit.Graphics.WebGpu.Native.Ktx2", ktx2.Message);
        Assert.Null(AssetDiagnostics.MissingKtx2(scene, hasTranscoder: true, WebGpuDiagnosticSource.Native));
    }

    [Fact]
    public void ACleanAssetHasNoNotes()
    {
        var scene = new Scene();
        scene.Add(new Node("box") { Mesh = Geometry.MeshBuilder.ToMesh("box", Geometry.MeshBuilder.Box(System.Numerics.Vector3.One, new Material())) });
        Assert.Empty(GltfReader.Read(GltfWriter.ToGlb(scene)).LoadNotes);
    }
}
