using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Renders a <see cref="Scene"/> with WebGPU. Everything is decided in C#: WGSL shaders, camera, lighting,
/// skinning matrices, sorting and the draw list. JavaScript only creates GPU objects by id and replays the
/// per-frame packet produced by <see cref="FrameBuilder"/>.
/// </summary>
public sealed partial class WebGpuRenderer : IAsyncDisposable
{
    private const string ModulePath = "./_content/Sufficit.Graphics.WebGpu/sufficit-graphics-webgpu.js";
    private readonly IJSObjectReference _module;
    private readonly IJSObjectReference _handle;
    private readonly DotNetObjectReference<Callbacks> _callbacks;
    private readonly WebGpuViewOptions _options;
    private FrameBuilder? _frame;

    private WebGpuRenderer(IJSObjectReference module, IJSObjectReference handle, DotNetObjectReference<Callbacks> callbacks, WebGpuViewOptions options)
    {
        (_module, _handle, _callbacks, _options) = (module, handle, callbacks, options);
        callbacks.Value.Owner = this;
        Lighting.ShadowMapSize = options.ShadowMapSize;
        if (options.ClearColor.Length >= 3) Lighting.Background = new System.Numerics.Vector3(options.ClearColor[0], options.ClearColor[1], options.ClearColor[2]);
    }

    /// <summary>Camera driven from C# (pointer input updates it when <see cref="WebGpuViewOptions.Interactive"/>).</summary>
    public OrbitCamera Camera { get; } = new();
    /// <summary>Default lighting.</summary>
    public SceneLighting Lighting { get; } = new();
    /// <summary>Scene currently displayed.</summary>
    public Scene? Scene { get; private set; }

    /// <summary>True when the browser exposes WebGPU.</summary>
    public static async Task<bool> IsSupportedAsync(IJSRuntime js)
    {
        var module = await js.InvokeAsync<IJSObjectReference>("import", ModulePath);
        try { return await module.InvokeAsync<bool>("isSupported"); }
        finally { await module.DisposeAsync(); }
    }

    /// <summary>Creates a renderer on <paramref name="canvas"/>.</summary>
    /// <param name="js">JS runtime.</param>
    /// <param name="canvas">Target canvas.</param>
    /// <param name="options">Options.</param>
    /// <param name="onFrame">Called before each frame with elapsed seconds (advance animation here).</param>
    public static async Task<WebGpuRenderer> CreateAsync(IJSRuntime js, ElementReference canvas, WebGpuViewOptions? options = null, Func<double, ValueTask>? onFrame = null)
    {
        options ??= new WebGpuViewOptions();
        var module = await js.InvokeAsync<IJSObjectReference>("import", ModulePath);
        var callbacks = DotNetObjectReference.Create(new Callbacks(onFrame));
        var handle = await module.InvokeAsync<IJSObjectReference>("create", canvas, new
        {
            options.ClearColor,
            options.SampleCount,
            options.Interactive,
            options.ShadowMapSize,
            // C# decides the scene depth convention: reverse-Z in a float buffer.
            Depth = new { Format = FrameBuilder.DepthFormat, Compare = FrameBuilder.DepthCompare, Clear = FrameBuilder.DepthClear },
            Shaders = new { WgslShaders.Scene, WgslShaders.Mipmap, Output = WgslShaders.Output(options.SampleCount > 1), WgslShaders.Equirect, WgslShaders.Prefilter,
                Water = WgslShaders.Water(options.SampleCount > 1), WgslShaders.Rain, WgslShaders.Bloom }
        }, callbacks);
        return new WebGpuRenderer(module, handle, callbacks, options);
    }

    /// <summary>Uploads <paramref name="scene"/> and starts drawing it.</summary>
    public async Task LoadAsync(Scene scene, bool frameCamera = true)
    {
        ArgumentNullException.ThrowIfNull(scene);
        _frame = null;
        if (!ReferenceEquals(Lighting.Environment, _uploadedEnvironment)) await SetEnvironmentAsync(Lighting.Environment);
        await _handle.InvokeVoidAsync("clear");
        var bounds = scene.ComputeBounds();
        var drawn = new Scene { Name = scene.Name };
        drawn.Nodes.AddRange(scene.Nodes);
        if (_options.Ground && !bounds.IsEmpty) drawn.Nodes.Add(Ground(bounds));

        var resources = new GpuResources(drawn, scene.Water);
        for (var i = 0; i < resources.Textures.Count; i++)
        {
            var (texture, srgb) = (resources.Textures[i].Texture, resources.Textures[i].Srgb);
            await _handle.InvokeVoidAsync("createTexture", i, texture.Image.Data.ToArray(), texture.Image.MimeType, srgb,
                (int)texture.Sampler.WrapS, (int)texture.Sampler.WrapT, texture.Sampler.MagFilter == TextureFilter.Nearest);
        }
        for (var i = 0; i < resources.Materials.Count; i++)
            await _handle.InvokeVoidAsync("createMaterial", i, resources.Materials[i].Uniform, resources.Materials[i].Textures);
        for (var i = 0; i < resources.Meshes.Count; i++)
        {
            var s = VertexStreams.Build(resources.Meshes[i]);
            await _handle.InvokeVoidAsync("createMesh", i, s.Positions, s.Normals, s.Uvs, s.Colors, s.Joints, s.Weights, s.Indices, s.IndexCount);
        }
        await _handle.InvokeVoidAsync("createMorph", System.Runtime.InteropServices.MemoryMarshal.AsBytes(resources.MorphDeltas.ToArray().AsSpan()).ToArray());
        var frame = new FrameBuilder(drawn, resources, scene);
        for (var i = 0; i < resources.Pipelines.Count; i++)
            await _handle.InvokeVoidAsync("createPipeline", i, resources.Pipelines[i].Blend, resources.Pipelines[i].Cull, resources.Pipelines[i].Topology,
                resources.Pipelines[i].Mask);
        if (frameCamera) Camera.Frame(bounds);
        Scene = scene;
        _frame = frame;
    }

    /// <summary>Frames the camera on the current scene.</summary>
    public void FrameScene()
    {
        if (Scene is not null) Camera.Frame(Scene.ComputeBounds());
    }

    /// <summary>Adapter, draw calls, frame rate and packet size.</summary>
    public ValueTask<WebGpuStats> StatsAsync() => _handle.InvokeAsync<WebGpuStats>("stats");

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        try
        {
            await _handle.InvokeVoidAsync("dispose");
            await _handle.DisposeAsync();
            await _module.DisposeAsync();
        }
        catch (JSDisconnectedException) { }
        _callbacks.Dispose();
    }

    private static Node Ground(BoundingBox bounds)
    {
        var size = Math.Max(bounds.Size.X, bounds.Size.Z) * 3;
        var material = new Material { Name = "ground", BaseColorFactor = new(.16f, .17f, .19f, 1), MetallicFactor = 0, RoughnessFactor = 1 };
        var radius = bounds.Size.Length() * .5f;
        return new Node("sg:ground")
        {
            Translation = new(bounds.Center.X, bounds.Min.Y - radius * .002f, bounds.Center.Z),
            Mesh = MeshBuilder.ToMesh("ground", MeshBuilder.Plane(size, size, material))
        };
    }

    private byte[] BuildFrame(int width, int height, bool full)
    {
        _aspect = height > 0 ? (float)width / height : 1;
        return _frame?.Build(Camera, _aspect, Lighting, full) ?? [];
    }
}
