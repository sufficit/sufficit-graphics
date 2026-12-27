using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

/// <summary>
/// An executor that accepts every call at once and keeps nothing: a <see cref="WebGpuRenderer"/> built on it runs its C#
/// frame path (<c>TryFrame</c>, what <c>FrameExports.Frame</c> calls in the browser on the main thread and in a worker) without
/// a browser.
/// </summary>
internal class FakeExecutorChannel : ExecutorChannel
{
    internal override ValueTask CreateTextureAsync(int id, byte[] data, string mime, bool srgb, int wrapS, int wrapT, bool nearest, string? label, int width, int height) => default;
    internal override ValueTask UpdateTextureAsync(int id, ReadOnlyMemory<byte> data, string mime, int width, int height) => default;
    internal override ValueTask<byte[]> ReadPixelsAsync(int x, int y, int width, int height, bool linear) => ValueTask.FromResult(Array.Empty<byte>());
    internal override ValueTask CreateMaterialAsync(int id, byte[] uniform, int[] textures, string? label) => default;
    /// <summary>Whether uniforms can be written synchronously, and how many were.</summary>
    internal bool Synchronous { get; init; } = true;
    internal int MaterialUpdates { get; private set; }
    internal override bool TryUpdateMaterial(int id, byte[] uniform)
    {
        if (Synchronous) MaterialUpdates++;
        return Synchronous;
    }
    /// <summary>Raw textures and materials created inside a synchronous frame.</summary>
    internal List<int> TexturesCreated { get; } = [];
    internal List<int> MaterialsCreated { get; } = [];
    internal override bool TryCreateRawTexture(int id, ReadOnlyMemory<byte> data, string mime, bool srgb, int wrapS, int wrapT, bool nearest,
        string? label, int width, int height)
    {
        if (Synchronous) TexturesCreated.Add(id);
        return Synchronous;
    }
    internal override bool TryCreateMaterial(int id, byte[] uniform, int[] textures, string? label)
    {
        if (Synchronous) MaterialsCreated.Add(id);
        return Synchronous;
    }
    internal override ValueTask CreateMeshAsync(int id, byte[] positions, byte[] normals, byte[] uvs, byte[] colors, byte[] joints, byte[] weights,
        byte[] tangents, byte[] indices, int indexCount, string? label) => default;
    /// <summary>Meshes created and released inside a synchronous frame.</summary>
    internal List<int> MeshesCreated { get; } = [];
    internal List<int> MeshesReleased { get; } = [];
    internal override bool TryCreateMesh(int id, byte[] positions, byte[] normals, byte[] uvs, byte[] colors, byte[] joints, byte[] weights,
        byte[] tangents, byte[] indices, int indexCount, string? label)
    {
        if (Synchronous) MeshesCreated.Add(id);
        return Synchronous;
    }
    internal override bool TryRelease(List<int> meshes, List<int> materials, List<int> textures)
    {
        // Copied: the renderer clears its lists after the call.
        if (Synchronous) MeshesReleased.AddRange(meshes);
        return Synchronous;
    }
    internal override ValueTask CreateMorphAsync(byte[] deltas) => default;
    internal override ValueTask CreatePipelineAsync(int id, bool blend, bool cull, string topology, bool mask, string? label, bool overdraw, uint features) => default;
    internal override ValueTask ReleaseAsync(List<int> meshes, List<int> materials, List<int> textures) => default;
    internal override ValueTask CreateEnvironmentAsync(int width, int height, byte[] equirect, int baseSize, int specularSize, float[] roughness,
        int samples, int lutSize, byte[] lut) => default;
    internal override ValueTask ClearEnvironmentAsync() => default;
    internal override ValueTask ClearAsync() => default;
    internal override ValueTask<WebGpuStats> StatsAsync() => ValueTask.FromResult(new WebGpuStats("fake", 0, 0, 0));
    internal override ValueTask<double[]?> TimingsAsync() => ValueTask.FromResult<double[]?>(null);
    internal override ValueTask<int> MaxTextureDimensionAsync() => ValueTask.FromResult(8192);
    internal override ValueTask RecoverAsync() => default;
    internal override ValueTask ReloadShadersAsync(Dictionary<string, string> shaders) => default;
    internal override ValueTask ResizeAsync(double width, double height, double ratio) => default;
    internal override ValueTask PointerAsync(string kind, double x, double y, int button, double width, double height) => default;
    internal override ValueTask WheelAsync(double delta) => default;
    internal override ValueTask DownloadAsync(byte[] data, string fileName) => default;
    public override ValueTask DisposeAsync() => default;
}
