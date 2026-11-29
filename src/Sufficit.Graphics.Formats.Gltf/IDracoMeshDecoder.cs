namespace Sufficit.Graphics.Formats.Gltf;

/// <summary>
/// Decodes <c>KHR_draco_mesh_compression</c> payloads. Set an implementation on <see cref="GltfReadOptions.DracoDecoder"/>;
/// the <c>Sufficit.Graphics.Formats.Gltf.Draco</c> package provides one in pure C#.
/// </summary>
public interface IDracoMeshDecoder
{
    /// <summary>Decodes one Draco mesh (the bytes of the extension's buffer view).</summary>
    DracoDecodedMesh Decode(ReadOnlySpan<byte> data);
}
