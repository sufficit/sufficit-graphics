using Microsoft.JSInterop;

namespace Sufficit.Graphics.WebGpu;

/// <summary>The executor channel of a Blazor host: the module and the executor handle are <see cref="IJSObjectReference"/>s.</summary>
internal sealed class BlazorExecutorChannel(IJSObjectReference module, IJSObjectReference handle) : ExecutorChannel
{
    internal override ValueTask CreateTextureAsync(int id, byte[] data, string mime, bool srgb, int wrapS, int wrapT,
        bool nearest, string? label, int width, int height) =>
        handle.InvokeVoidAsync("createTexture", id, data, mime, srgb, wrapS, wrapT, nearest, label, width, height);

    internal override ValueTask UpdateTextureAsync(int id, ReadOnlyMemory<byte> data, string mime, int width, int height) =>
        handle.InvokeVoidAsync("updateTexture", id, Whole(data), mime, width, height);

    internal override ValueTask<byte[]> ReadPixelsAsync(int x, int y, int width, int height, bool linear) =>
        handle.InvokeAsync<byte[]>("readPixels", x, y, width, height, linear);

    // JS interop sends whole arrays: an image's own texel array goes as it is, anything else is copied.
    private static byte[] Whole(ReadOnlyMemory<byte> data) =>
        System.Runtime.InteropServices.MemoryMarshal.TryGetArray(data, out var segment) && segment.Offset == 0 && segment.Count == segment.Array!.Length
            ? segment.Array : data.ToArray();

    internal override bool TryUpdateMaterial(int id, byte[] uniform)
    {
        if (handle is not IJSInProcessObjectReference direct) return false;
        direct.InvokeVoid("updateMaterial", id, uniform);
        return true;
    }

    internal override ValueTask CreateMaterialAsync(int id, byte[] uniform, int[] textures, string? label) =>
        handle.InvokeVoidAsync("createMaterial", id, uniform, textures, label);

    // Raw texels are created before createTexture returns its promise, which nobody has to await.
    internal override bool TryCreateRawTexture(int id, ReadOnlyMemory<byte> data, string mime, bool srgb, int wrapS, int wrapT,
        bool nearest, string? label, int width, int height)
    {
        if (handle is not IJSInProcessObjectReference direct) return false;
        direct.InvokeVoid("createTexture", id, Whole(data), mime, srgb, wrapS, wrapT, nearest, label, width, height);
        return true;
    }

    internal override bool TryCreateMaterial(int id, byte[] uniform, int[] textures, string? label)
    {
        if (handle is not IJSInProcessObjectReference direct) return false;
        direct.InvokeVoid("createMaterial", id, uniform, textures, label);
        return true;
    }

    internal override ValueTask CreateMeshAsync(int id, byte[] positions, byte[] normals, byte[] uvs, byte[] colors,
        byte[] joints, byte[] weights, byte[] tangents, byte[] indices, int indexCount, string? label) =>
        handle.InvokeVoidAsync("createMesh", id, positions, normals, uvs, colors, joints, weights, tangents, indices, indexCount, label);

    internal override bool TryCreateMesh(int id, byte[] positions, byte[] normals, byte[] uvs, byte[] colors,
        byte[] joints, byte[] weights, byte[] tangents, byte[] indices, int indexCount, string? label)
    {
        if (handle is not IJSInProcessObjectReference direct) return false;
        direct.InvokeVoid("createMesh", id, positions, normals, uvs, colors, joints, weights, tangents, indices, indexCount, label);
        return true;
    }

    internal override bool TryRelease(List<int> meshes, List<int> materials, List<int> textures)
    {
        if (handle is not IJSInProcessObjectReference direct) return false;
        direct.InvokeVoid("release", meshes, materials, textures);
        return true;
    }

    internal override ValueTask CreateMorphAsync(byte[] deltas) => handle.InvokeVoidAsync("createMorph", deltas);

    internal override ValueTask CreatePipelineAsync(int id, bool blend, bool cull, string topology, bool mask,
        string? label, bool overdraw, uint features) =>
        handle.InvokeVoidAsync("createPipeline", id, blend, cull, topology, mask, label, overdraw, features);

    internal override ValueTask ReleaseAsync(List<int> meshes, List<int> materials, List<int> textures) =>
        handle.InvokeVoidAsync("release", meshes, materials, textures);

    internal override ValueTask CreateEnvironmentAsync(int width, int height, byte[] equirect, int baseSize,
        int specularSize, float[] roughness, int samples, int lutSize, byte[] lut) =>
        handle.InvokeVoidAsync("createEnvironment", width, height, equirect, baseSize, specularSize, roughness, samples, lutSize, lut);

    internal override ValueTask ClearEnvironmentAsync() => handle.InvokeVoidAsync("clearEnvironment");

    internal override ValueTask ClearAsync() => handle.InvokeVoidAsync("clear");

    internal override ValueTask<WebGpuStats> StatsAsync() => handle.InvokeAsync<WebGpuStats>("stats");

    internal override ValueTask<double[]?> TimingsAsync() => handle.InvokeAsync<double[]?>("timings");

    internal override ValueTask<int> MaxTextureDimensionAsync() => handle.InvokeAsync<int>("maxTextureDimension");

    internal override ValueTask RecoverAsync() => handle.InvokeVoidAsync("recover");

    internal override ValueTask ReloadShadersAsync(Dictionary<string, string> shaders) =>
        handle.InvokeVoidAsync("reloadShaders", shaders);

    internal override ValueTask ResizeAsync(double width, double height, double ratio) =>
        handle.InvokeVoidAsync("resize", width, height, ratio);

    internal override ValueTask PointerAsync(string kind, double x, double y, int button, double width, double height) => kind switch
    {
        "down" => handle.InvokeVoidAsync("pointerDown", x, y, button),
        "move" => handle.InvokeVoidAsync("pointerMove", x, y),
        "up" => handle.InvokeVoidAsync("pointerUp", x, y, width, height),
        _ => handle.InvokeVoidAsync("pointerCancel"),
    };

    internal override ValueTask WheelAsync(double delta) => handle.InvokeVoidAsync("wheel", delta);

    internal override ValueTask DownloadAsync(byte[] data, string fileName) =>
        module.InvokeVoidAsync("download", data, fileName);

    public override async ValueTask DisposeAsync()
    {
        await handle.InvokeVoidAsync("dispose");
        await handle.DisposeAsync();
        await module.DisposeAsync();
    }
}
