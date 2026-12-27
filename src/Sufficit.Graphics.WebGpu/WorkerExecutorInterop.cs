using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// JavaScript entry points of <c>sufficit-graphics-webgpu-host.js</c>, the executor host for a .NET WebAssembly runtime
/// without Blazor. Byte arrays travel as memory views and the host copies them before any await.
/// </summary>
[SupportedOSPlatform("browser")]
internal static partial class WorkerExecutorInterop
{
    internal const string Module = "sufficit-graphics-webgpu-host";

    /// <summary>The adapter's description and optional features as JSON (<c>adapterFacts()</c>), or <c>null</c> without an adapter.</summary>
    [JSImport("adapterFacts", Module)]
    internal static partial Task<string?> AdapterFacts();

    [JSImport("create", Module)]
    internal static partial Task<JSObject> Create(JSObject canvas, string optionsJson, int renderer);

    [JSImport("createTexture", Module)]
    internal static partial Task CreateTexture(JSObject api, int id, [JSMarshalAs<JSType.MemoryView>] ArraySegment<byte> data,
        string mime, bool srgb, int wrapS, int wrapT, bool nearest, string? label, int width, int height);

    [JSImport("updateTexture", Module)]
    internal static partial Task UpdateTexture(JSObject api, int id, [JSMarshalAs<JSType.MemoryView>] ArraySegment<byte> data,
        string mime, int width, int height);

    /// <summary>The readback of the next drawn frame, as a <c>Uint8Array</c> (see <see cref="PixelReadback"/>).</summary>
    [JSImport("readPixels", Module)]
    internal static partial Task<JSObject> ReadPixels(JSObject api, int x, int y, int width, int height, bool linear);

    /// <summary>Copies a <c>Uint8Array</c> into <paramref name="target"/> (its length).</summary>
    [JSImport("copyBytes", Module)]
    internal static partial void CopyBytes(JSObject source, [JSMarshalAs<JSType.MemoryView>] Span<byte> target);

    /// <summary>Posts unpacked pixels to a page with <c>postMessage</c>, transferring a copy of the bytes.</summary>
    [JSImport("postPixels", Module)]
    internal static partial void PostPixels(JSObject? target, int renderer, string? tag, int width, int height, string format,
        [JSMarshalAs<JSType.MemoryView>] ArraySegment<byte> data);

    [JSImport("createMaterial", Module)]
    internal static partial Task CreateMaterial(JSObject api, int id, [JSMarshalAs<JSType.MemoryView>] ArraySegment<byte> uniform,
        [JSMarshalAs<JSType.Array<JSType.Number>>] int[] textures, string? label);

    /// <summary><see cref="CreateTexture"/> without a promise, for raw texels in the synchronous frame.</summary>
    [JSImport("createRawTextureNow", Module)]
    internal static partial void CreateRawTextureNow(JSObject api, int id, [JSMarshalAs<JSType.MemoryView>] ArraySegment<byte> data,
        string mime, bool srgb, int wrapS, int wrapT, bool nearest, string? label, int width, int height);

    /// <summary><see cref="CreateMaterial"/> without a promise, for the synchronous frame.</summary>
    [JSImport("createMaterialNow", Module)]
    internal static partial void CreateMaterialNow(JSObject api, int id, [JSMarshalAs<JSType.MemoryView>] ArraySegment<byte> uniform,
        [JSMarshalAs<JSType.Array<JSType.Number>>] int[] textures, string? label);

    [JSImport("updateMaterial", Module)]
    internal static partial void UpdateMaterial(JSObject api, int id, [JSMarshalAs<JSType.MemoryView>] ArraySegment<byte> uniform);

    [JSImport("createMesh", Module)]
    internal static partial Task CreateMesh(JSObject api, int id, [JSMarshalAs<JSType.MemoryView>] ArraySegment<byte> positions,
        [JSMarshalAs<JSType.MemoryView>] ArraySegment<byte> normals, [JSMarshalAs<JSType.MemoryView>] ArraySegment<byte> uvs,
        [JSMarshalAs<JSType.MemoryView>] ArraySegment<byte> colors, [JSMarshalAs<JSType.MemoryView>] ArraySegment<byte> joints,
        [JSMarshalAs<JSType.MemoryView>] ArraySegment<byte> weights, [JSMarshalAs<JSType.MemoryView>] ArraySegment<byte> tangents,
        [JSMarshalAs<JSType.MemoryView>] ArraySegment<byte> indices, int indexCount, string? label);

    /// <summary><see cref="CreateMesh"/> without a promise, for the synchronous frame.</summary>
    [JSImport("createMeshNow", Module)]
    internal static partial void CreateMeshNow(JSObject api, int id, [JSMarshalAs<JSType.MemoryView>] ArraySegment<byte> positions,
        [JSMarshalAs<JSType.MemoryView>] ArraySegment<byte> normals, [JSMarshalAs<JSType.MemoryView>] ArraySegment<byte> uvs,
        [JSMarshalAs<JSType.MemoryView>] ArraySegment<byte> colors, [JSMarshalAs<JSType.MemoryView>] ArraySegment<byte> joints,
        [JSMarshalAs<JSType.MemoryView>] ArraySegment<byte> weights, [JSMarshalAs<JSType.MemoryView>] ArraySegment<byte> tangents,
        [JSMarshalAs<JSType.MemoryView>] ArraySegment<byte> indices, int indexCount, string? label);

    [JSImport("createMorph", Module)]
    internal static partial Task CreateMorph(JSObject api, [JSMarshalAs<JSType.MemoryView>] ArraySegment<byte> deltas);

    [JSImport("createPipeline", Module)]
    internal static partial Task CreatePipeline(JSObject api, int id, bool blend, bool cull, string topology, bool mask,
        string? label, bool overdraw, double features);

    [JSImport("release", Module)]
    internal static partial Task Release(JSObject api, [JSMarshalAs<JSType.Array<JSType.Number>>] int[] meshes,
        [JSMarshalAs<JSType.Array<JSType.Number>>] int[] materials, [JSMarshalAs<JSType.Array<JSType.Number>>] int[] textures);

    /// <summary><see cref="Release"/> without a promise, for the synchronous frame.</summary>
    [JSImport("releaseNow", Module)]
    internal static partial void ReleaseNow(JSObject api, [JSMarshalAs<JSType.Array<JSType.Number>>] int[] meshes,
        [JSMarshalAs<JSType.Array<JSType.Number>>] int[] materials, [JSMarshalAs<JSType.Array<JSType.Number>>] int[] textures);

    [JSImport("createEnvironment", Module)]
    internal static partial Task CreateEnvironment(JSObject api, int width, int height,
        [JSMarshalAs<JSType.MemoryView>] ArraySegment<byte> equirect, int baseSize, int specularSize,
        [JSMarshalAs<JSType.Array<JSType.Number>>] double[] roughness, int samples, int lutSize,
        [JSMarshalAs<JSType.MemoryView>] ArraySegment<byte> lut);

    /// <summary>Posts each frame's annotation placements (and the names when they change) to a target with <c>postMessage</c>.</summary>
    [JSImport("annotationTarget", Module)]
    internal static partial void AnnotationTarget(JSObject api, JSObject? target);

    [JSImport("call", Module)]
    internal static partial Task Call(JSObject api, string method);

    [JSImport("stats", Module)]
    internal static partial Task<string> Stats(JSObject api);

    /// <summary>The raw (kind, nanoseconds) pairs as JSON, or <c>null</c> without timestamp queries.</summary>
    [JSImport("timings", Module)]
    internal static partial Task<string> Timings(JSObject api);

    [JSImport("maxTextureDimension", Module)]
    internal static partial Task<int> MaxTextureDimension(JSObject api);

    [JSImport("reloadShaders", Module)]
    internal static partial Task ReloadShaders(JSObject api, string shadersJson);

    [JSImport("resize", Module)]
    internal static partial void Resize(JSObject api, double width, double height, double ratio);

    [JSImport("pointer", Module)]
    internal static partial void Pointer(JSObject api, string kind, double x, double y, int button, double width, double height);

    [JSImport("wheel", Module)]
    internal static partial void Wheel(JSObject api, double delta);
}
