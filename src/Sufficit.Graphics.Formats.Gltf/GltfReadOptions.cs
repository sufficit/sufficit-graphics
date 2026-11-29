namespace Sufficit.Graphics.Formats.Gltf;

/// <summary>Options for <see cref="GltfReader"/>.</summary>
public sealed class GltfReadOptions
{
    /// <summary>
    /// Resolves external URIs (buffers and images) relative to the asset. The default reads files
    /// next to the asset when a base directory is known; return null to skip an image.
    /// </summary>
    public Func<string, byte[]?>? ResolveUri { get; set; }

    /// <summary>Scene index to load; null uses the asset's default scene (or the first one).</summary>
    public int? SceneIndex { get; set; }

    /// <summary>Skip image bytes, keeping only URIs and MIME types.</summary>
    public bool SkipImages { get; set; }

    /// <summary>Compute smooth normals for triangle primitives that have none.</summary>
    public bool GenerateMissingNormals { get; set; } = true;

    /// <summary>
    /// Decoder for <c>KHR_draco_mesh_compression</c> primitives. Null rejects Draco assets with a message naming the
    /// <c>Sufficit.Graphics.Formats.Gltf.Draco</c> package, which provides a pure C# decoder.
    /// </summary>
    public IDracoMeshDecoder? DracoDecoder { get; set; }
}
