using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using System.Text.Json;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// The executor channel of a host without Blazor (a worker running plain .NET on an <c>OffscreenCanvas</c>): calls go
/// through <see cref="WorkerExecutorInterop"/> and the api object that <c>create()</c> returned.
/// </summary>
[SupportedOSPlatform("browser")]
internal sealed class WorkerExecutorChannel(JSObject api) : ExecutorChannel
{
    /// <summary>Posts the annotation placements of every frame to <paramref name="target"/> (see <see cref="WebGpuRenderer.SendAnnotations"/>).</summary>
    internal void AnnotationTarget(JSObject? target) => WorkerExecutorInterop.AnnotationTarget(api, target);


    internal override ValueTask CreateTextureAsync(int id, byte[] data, string mime, bool srgb, int wrapS, int wrapT,
        bool nearest, string? label, int width, int height) =>
        new(WorkerExecutorInterop.CreateTexture(api, id, data, mime, srgb, wrapS, wrapT, nearest, label, width, height));

    internal override ValueTask UpdateTextureAsync(int id, ReadOnlyMemory<byte> data, string mime, int width, int height) =>
        new(WorkerExecutorInterop.UpdateTexture(api, id, Segment(data), mime, width, height));

    // The pixels arrive as a Uint8Array in the worker's JS heap: one copy into a managed array.
    internal override async ValueTask<byte[]> ReadPixelsAsync(int x, int y, int width, int height, bool linear)
    {
        using var bytes = await WorkerExecutorInterop.ReadPixels(api, x, y, width, height, linear);
        var result = new byte[bytes.GetPropertyAsInt32("byteLength")];
        WorkerExecutorInterop.CopyBytes(bytes, result);
        return result;
    }

    // Memory views need an array segment: an image's own array goes without a copy.
    private static ArraySegment<byte> Segment(ReadOnlyMemory<byte> data) =>
        System.Runtime.InteropServices.MemoryMarshal.TryGetArray(data, out var segment) ? segment : new ArraySegment<byte>(data.ToArray());

    internal override bool TryUpdateMaterial(int id, byte[] uniform)
    {
        WorkerExecutorInterop.UpdateMaterial(api, id, uniform);
        return true;
    }

    internal override ValueTask CreateMaterialAsync(int id, byte[] uniform, int[] textures, string? label) =>
        new(WorkerExecutorInterop.CreateMaterial(api, id, uniform, textures, label));

    internal override bool TryCreateRawTexture(int id, ReadOnlyMemory<byte> data, string mime, bool srgb, int wrapS, int wrapT,
        bool nearest, string? label, int width, int height)
    {
        WorkerExecutorInterop.CreateRawTextureNow(api, id, Segment(data), mime, srgb, wrapS, wrapT, nearest, label, width, height);
        return true;
    }

    internal override bool TryCreateMaterial(int id, byte[] uniform, int[] textures, string? label)
    {
        WorkerExecutorInterop.CreateMaterialNow(api, id, uniform, textures, label);
        return true;
    }

    internal override ValueTask CreateMeshAsync(int id, byte[] positions, byte[] normals, byte[] uvs, byte[] colors,
        byte[] joints, byte[] weights, byte[] tangents, byte[] indices, int indexCount, string? label) =>
        new(WorkerExecutorInterop.CreateMesh(api, id, positions, normals, uvs, colors, joints, weights, tangents, indices, indexCount, label));

    internal override bool TryCreateMesh(int id, byte[] positions, byte[] normals, byte[] uvs, byte[] colors,
        byte[] joints, byte[] weights, byte[] tangents, byte[] indices, int indexCount, string? label)
    {
        WorkerExecutorInterop.CreateMeshNow(api, id, positions, normals, uvs, colors, joints, weights, tangents, indices, indexCount, label);
        return true;
    }

    internal override bool TryRelease(List<int> meshes, List<int> materials, List<int> textures)
    {
        WorkerExecutorInterop.ReleaseNow(api, [.. meshes], [.. materials], [.. textures]);
        return true;
    }

    internal override ValueTask CreateMorphAsync(byte[] deltas) => new(WorkerExecutorInterop.CreateMorph(api, deltas));

    internal override ValueTask CreatePipelineAsync(int id, bool blend, bool cull, string topology, bool mask,
        string? label, bool overdraw, uint features) =>
        new(WorkerExecutorInterop.CreatePipeline(api, id, blend, cull, topology, mask, label, overdraw, features));

    internal override ValueTask ReleaseAsync(List<int> meshes, List<int> materials, List<int> textures) =>
        new(WorkerExecutorInterop.Release(api, [.. meshes], [.. materials], [.. textures]));

    internal override ValueTask CreateEnvironmentAsync(int width, int height, byte[] equirect, int baseSize,
        int specularSize, float[] roughness, int samples, int lutSize, byte[] lut) =>
        new(WorkerExecutorInterop.CreateEnvironment(api, width, height, equirect, baseSize, specularSize,
            Array.ConvertAll(roughness, value => (double)value), samples, lutSize, lut));

    internal override ValueTask ClearEnvironmentAsync() => new(WorkerExecutorInterop.Call(api, "clearEnvironment"));

    internal override ValueTask ClearAsync() => new(WorkerExecutorInterop.Call(api, "clear"));

    internal override async ValueTask<WebGpuStats> StatsAsync() =>
        JsonSerializer.Deserialize(await WorkerExecutorInterop.Stats(api), WebGpuJsonContext.Default.WebGpuStats)!;

    internal override async ValueTask<double[]?> TimingsAsync() =>
        JsonSerializer.Deserialize(await WorkerExecutorInterop.Timings(api), WebGpuJsonContext.Default.DoubleArray);

    internal override ValueTask<int> MaxTextureDimensionAsync() => new(WorkerExecutorInterop.MaxTextureDimension(api));

    internal override ValueTask RecoverAsync() => new(WorkerExecutorInterop.Call(api, "recover"));

    internal override ValueTask ReloadShadersAsync(Dictionary<string, string> shaders) =>
        new(WorkerExecutorInterop.ReloadShaders(api, ExecutorOptionsJson.Shaders(shaders)));

    internal override ValueTask ResizeAsync(double width, double height, double ratio)
    {
        WorkerExecutorInterop.Resize(api, width, height, ratio);
        return ValueTask.CompletedTask;
    }

    internal override ValueTask PointerAsync(string kind, double x, double y, int button, double width, double height)
    {
        WorkerExecutorInterop.Pointer(api, kind, x, y, button, width, height);
        return ValueTask.CompletedTask;
    }

    internal override ValueTask WheelAsync(double delta)
    {
        WorkerExecutorInterop.Wheel(api, delta);
        return ValueTask.CompletedTask;
    }

    // A worker has no document to save a file from.
    internal override ValueTask DownloadAsync(byte[] data, string fileName) =>
        throw new InvalidOperationException("A worker host cannot download files; use CaptureAsync and save the bytes from the page.");

    public override async ValueTask DisposeAsync()
    {
        await WorkerExecutorInterop.Call(api, "dispose");
        api.Dispose();
    }
}
