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

    internal abstract ValueTask CreateMaterialAsync(int id, byte[] uniform, int[] textures, string? label);

    internal abstract ValueTask CreateMeshAsync(int id, byte[] positions, byte[] normals, byte[] uvs, byte[] colors,
        byte[] joints, byte[] weights, byte[] tangents, byte[] indices, int indexCount, string? label);

    internal abstract ValueTask CreateMorphAsync(byte[] deltas);

    internal abstract ValueTask CreatePipelineAsync(int id, bool blend, bool cull, string topology, bool mask,
        string? label, bool overdraw);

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

    /// <summary>Saves bytes as a file in the browser (capture downloads).</summary>
    internal abstract ValueTask DownloadAsync(byte[] data, string fileName);

    /// <summary>Destroys the executor and releases the transport.</summary>
    public abstract ValueTask DisposeAsync();
}
