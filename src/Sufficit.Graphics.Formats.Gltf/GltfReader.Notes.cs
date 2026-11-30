using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.Formats.Gltf;

public sealed partial class GltfReader
{
    private int _derivedNormals, _derivedTangents, _dracoPrimitives;

    // Load-time facts for Scene.LoadNotes: what the reader ignored, required, derived or decoded. C# words them here;
    // renderers report them as diagnostics.
    private void CollectNotes()
    {
        var notes = _scene.LoadNotes;
        var required = new HashSet<string>(StringComparer.Ordinal);
        if (_root.TryGetProperty("extensionsRequired", out var requiredList))
            foreach (var e in requiredList.EnumerateArray()) if (e.GetString() is { } name) required.Add(name);
        if (_root.TryGetProperty("extensionsUsed", out var used))
            foreach (var e in used.EnumerateArray())
            {
                if (e.GetString() is not { } name || IsSupported(name)) continue;
                notes.Add(new AssetNote(AssetNoteKind.IgnoredExtension,
                    $"The asset uses {name}, which this reader does not implement: its data is ignored and the asset may look different.", name));
            }
        foreach (var name in required.Order(StringComparer.Ordinal))
            notes.Add(new AssetNote(AssetNoteKind.RequiredExtension, $"The asset requires {name} (supported).", name));
        if (_derivedNormals > 0)
            notes.Add(new AssetNote(AssetNoteKind.DerivedNormals, $"{Primitives(_derivedNormals)} had no normals; smooth normals were computed.", Count: _derivedNormals));
        var tangents = 0;
        foreach (var mesh in _meshes)
            foreach (var primitive in mesh.Primitives)
                if (primitive.Material?.NormalTexture is not null && primitive.Tangents is null) tangents++;
        if (_derivedTangents > 0)
            notes.Add(new AssetNote(AssetNoteKind.DerivedTangents,
                $"{Primitives(_derivedTangents)} with a normal map had no TANGENT; tangents were computed from the UVs (MikkTSpace weighting).", Count: _derivedTangents));
        if (tangents > 0)
            notes.Add(new AssetNote(AssetNoteKind.DerivedTangents,
                $"{Primitives(tangents)} with a normal map had no TANGENT; the shader derives a tangent frame from screen derivatives.", Count: tangents));
        var ktx2 = 0;
        foreach (var image in _images) if (image.MimeType == "image/ktx2") ktx2++;
        if (ktx2 > 0)
            notes.Add(new AssetNote(AssetNoteKind.Ktx2Textures, $"{ktx2} KTX2 image{(ktx2 == 1 ? "" : "s")} (Basis Universal) need a transcoder: "
                + "the browser loads it on demand; natively reference Sufficit.Graphics.WebGpu.Native.Ktx2 and call UseKtx2().", GltfExtensions.TextureBasisu, ktx2));
        if (_dracoPrimitives > 0)
            notes.Add(new AssetNote(AssetNoteKind.CompressedGeometry, $"{Primitives(_dracoPrimitives)} decoded from Draco.",
                GltfExtensions.DracoMeshCompression, _dracoPrimitives));
        if (_meshoptViews.Count > 0)
            notes.Add(new AssetNote(AssetNoteKind.CompressedGeometry, $"{_meshoptViews.Count} buffer view{(_meshoptViews.Count == 1 ? "" : "s")} decoded from meshopt.",
                GltfExtensions.MeshoptCompression, _meshoptViews.Count));
    }

    private bool IsSupported(string extension) => GltfExtensions.Supported.Contains(extension)
        || (extension == GltfExtensions.DracoMeshCompression && _options.DracoDecoder is not null);

    private static string Primitives(int count) => count == 1 ? "1 primitive" : $"{count} primitives";
}
