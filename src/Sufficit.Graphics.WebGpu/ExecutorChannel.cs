namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Every call from C# to the JavaScript executor. The renderer talks to the executor only through this type, so a host
/// other than Blazor (a worker running plain .NET on an <c>OffscreenCanvas</c>) can supply its own transport.
/// Arguments and order match the executor's methods in <c>sufficit-graphics-webgpu.js</c>.
/// </summary>
internal abstract class ExecutorChannel : IAsyncDisposable
{
    internal abstract ValueTask CreateTextureAsync(int id, byte[] data, string mime, bool srgb, int wrapS, int wrapT,
        bool nearest, string? label, int width, int height);

    /// <summary>
    /// Writes new texels into texture <paramref name="id"/> (same size and format as when it was created: a raw image edited
    /// with <c>Image.SetPixels</c>) and rebuilds its mips.
    /// </summary>
    internal abstract ValueTask UpdateTextureAsync(int id, ReadOnlyMemory<byte> data, string mime, int width, int height);

    /// <summary>
    /// Copies a region of the next drawn frame's output (or its linear scene target) and returns it in the layout of
    /// <see cref="PixelReadback"/>.
    /// </summary>
    internal abstract ValueTask<byte[]> ReadPixelsAsync(int x, int y, int width, int height, bool linear);

    internal abstract ValueTask CreateMaterialAsync(int id, byte[] uniform, int[] textures, string? label);

    /// <summary>
    /// Writes the uniform of an existing material whose textures did not change, inside the current call. False when this
    /// transport cannot call the executor synchronously; the caller then uses <see cref="CreateMaterialAsync"/>.
    /// </summary>
    internal virtual bool TryUpdateMaterial(int id, byte[] uniform) => false;

    /// <summary>
    /// Creates a texture of raw texels (<see cref="RawTexels"/>, nothing to decode) inside the current call. False, with
    /// nothing sent, when this transport cannot call the executor synchronously; the caller then uses <see cref="CreateTextureAsync"/>.
    /// </summary>
    internal virtual bool TryCreateRawTexture(int id, ReadOnlyMemory<byte> data, string mime, bool srgb, int wrapS, int wrapT,
        bool nearest, string? label, int width, int height) => false;

    /// <summary>Creates a material inside the current call. False, with nothing sent, when only <see cref="CreateMaterialAsync"/> can.</summary>
    internal virtual bool TryCreateMaterial(int id, byte[] uniform, int[] textures, string? label) => false;

    internal abstract ValueTask CreateMeshAsync(int id, byte[] positions, byte[] normals, byte[] uvs, byte[] colors,
        byte[] joints, byte[] weights, byte[] tangents, byte[] indices, int indexCount, string? label);

    /// <summary>
    /// Creates a mesh inside the current call. False, with nothing sent, when this transport cannot call the executor
    /// synchronously; the caller then uses <see cref="CreateMeshAsync"/>.
    /// </summary>
    internal virtual bool TryCreateMesh(int id, byte[] positions, byte[] normals, byte[] uvs, byte[] colors,
        byte[] joints, byte[] weights, byte[] tangents, byte[] indices, int indexCount, string? label) => false;

    /// <summary>Releases resources inside the current call. False, with nothing sent, when only <see cref="ReleaseAsync"/> can.</summary>
    internal virtual bool TryRelease(List<int> meshes, List<int> materials, List<int> textures) => false;

    internal abstract ValueTask CreateMorphAsync(byte[] deltas);

    internal abstract ValueTask CreatePipelineAsync(int id, bool blend, bool cull, string topology, bool mask,
        string? label, bool overdraw, uint features);

    internal abstract ValueTask ReleaseAsync(List<int> meshes, List<int> materials, List<int> textures);

    internal abstract ValueTask CreateEnvironmentAsync(int width, int height, byte[] equirect, int baseSize,
        int specularSize, float[] roughness, int samples, int lutSize, byte[] lut);

    internal abstract ValueTask ClearEnvironmentAsync();

    internal abstract ValueTask ClearAsync();

    internal abstract ValueTask<WebGpuStats> StatsAsync();

    internal abstract ValueTask<double[]?> TimingsAsync();

    internal abstract ValueTask<int> MaxTextureDimensionAsync();

    internal abstract ValueTask RecoverAsync();

    internal abstract ValueTask ReloadShadersAsync(Dictionary<string, string> shaders);

    /// <summary>Drawing size in CSS pixels and pixel ratio, for a canvas without layout (an <c>OffscreenCanvas</c>).</summary>
    internal abstract ValueTask ResizeAsync(double width, double height, double ratio);

    /// <summary>
    /// Pointer input for a canvas without DOM events: <paramref name="kind"/> is <c>down</c>, <c>move</c>, <c>up</c> or
    /// <c>cancel</c>; positions are CSS pixels relative to the canvas, whose size is <paramref name="width"/> by
    /// <paramref name="height"/>.
    /// </summary>
    internal abstract ValueTask PointerAsync(string kind, double x, double y, int button, double width, double height);

    /// <summary>Wheel input for a canvas without DOM events.</summary>
    internal abstract ValueTask WheelAsync(double delta);

    /// <summary>Saves bytes as a file in the browser (capture downloads).</summary>
    internal abstract ValueTask DownloadAsync(byte[] data, string fileName);

    /// <summary>Destroys the executor and releases the transport.</summary>
    public abstract ValueTask DisposeAsync();
}
