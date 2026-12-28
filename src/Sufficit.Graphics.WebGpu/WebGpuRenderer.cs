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
public sealed partial class WebGpuRenderer : IAsyncDisposable, IRendererGauges
{
    private const string ModulePath = "./_content/Sufficit.Graphics.WebGpu/sufficit-graphics-webgpu.js";
    private readonly ExecutorChannel _executor;
    private readonly DotNetObjectReference<Callbacks> _callbacks;
    private readonly WebGpuViewOptions _options;
    private FrameBuilder? _frame;
    private readonly GpuMemoryEstimator _memory = new();
    // Canvas size of the last frame, for the render-target estimate.
    private (int Width, int Height) _size;

    private WebGpuRenderer(ExecutorChannel executor, DotNetObjectReference<Callbacks> callbacks, WebGpuViewOptions options, int id, RenderQuality quality)
    {
        (_executor, _callbacks, _options, _id, Quality) = (executor, callbacks, options, id, quality);
        _scale = new RenderScale(quality.DynamicResolution);
        Live[id] = this;
        WebGpuTelemetry.Track(this);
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
        // Quality is decided in C# from the adapter's facts before the device exists (sample count, shadow size, f16).
        (options, var quality) = Decide(options, await module.InvokeAsync<AdapterFacts?>("adapterFacts"));
        var callbacks = DotNetObjectReference.Create(new Callbacks(onFrame));
        var id = NextId();
        var handle = await module.InvokeAsync<IJSObjectReference>("create", canvas, new
        {
            // Lets the executor ask for frames through the synchronous exports (see FrameExports).
            Renderer = id,
            Exports = typeof(FrameExports).FullName,
            Assembly = typeof(FrameExports).Assembly.GetName().Name + ".dll",
            options.ClearColor,
            options.SampleCount,
            options.Interactive,
            options.ShadowMapSize,
            // The executor caps window.devicePixelRatio at this when it sizes the canvas (0: no cap).
            options.MaxPixelRatio,
            // The floor of the canvas pixel ratio when C# asks for a smaller canvas (dynamic resolution; 0: never smaller).
            MinPixelRatio = options.DynamicResolution?.MinPixelRatio ?? 0,
            // Timestamp queries per pass (requested only when the adapter has them) and the pass table C# owns.
            options.GpuTiming,
            options.Labels,
            options.ProgressiveTextures,
            // Optional device features C# decided to use (half precision); the executor asks for those the adapter has.
            Features = RenderQualityDecision.Features(options),
            PassKinds = GpuTimings.PassKinds,
            PassLabels = GpuTimings.PassLabels,
            TimingQueries = GpuTimings.QueryCapacity,
            TimingRing = GpuTimings.Ring,
            TimingFrames = GpuTimings.MeanFrames,
            TimingFrameMark = GpuTimings.FrameMark,
            // KTX2 textures: GPU formats to transcode to, in order of preference (the executor checks device features).
            CompressedTextures = CompressedTextureFormat.Preferred,
            // C# decides the scene depth convention: reverse-Z in a float buffer.
            Depth = new { Format = FrameBuilder.DepthFormat, Compare = FrameBuilder.DepthCompare, Clear = FrameBuilder.DepthClear },
            // And the shadow map formats: 16-bit cascades, 32-bit float for spot and point lights, rgba8 transmissive tint.
            ShadowFormats = new { Cascade = FrameBuilder.CascadeShadowFormat, Local = FrameBuilder.LocalShadowFormat, Tint = FrameBuilder.TintShadowFormat },
            // Every WGSL module by name (scene, mipmap, output, equirect, prefilter, water, rain, bloom); ReloadShadersAsync replaces them.
            Shaders = WgslSources.Resolve(null, options.SampleCount, options.HalfPrecision, options.LocalShadowTaps, options.FogSteps)
        }, callbacks);
        var executor = new BlazorExecutorChannel(module, handle);
        return new WebGpuRenderer(executor, callbacks, options, id, quality) { _maxTextureDimension = await executor.MaxTextureDimensionAsync() };
    }

    /// <summary>
    /// Uploads <paramref name="scene"/> and starts drawing it. The scene stays live: nodes, meshes, materials and
    /// lights added, removed or edited afterwards are picked up on the next frame, and only what is new is uploaded.
    /// Meshes, materials and textures that nothing references any more are released from the GPU; hide a node
    /// (<see cref="Node.Visible"/>) instead of removing it to keep them.
    /// </summary>
    public async Task LoadAsync(Scene scene, bool frameCamera = true)
    {
        using var activity = WebGpuTelemetry.Source.StartActivity("graphics.load");
        ArgumentNullException.ThrowIfNull(scene);
        foreach (var note in AssetDiagnostics.From(scene, WebGpuDiagnosticSource.Browser)) Report(note);
        await LoadResourcesAsync(scene, frameCamera);
    }

    // The resources were built for another DebugGeometry (the wireframe and overdraw views need their own).
    private bool NeedsRebuild => _resources is { } resources && resources.Geometry != DebugGeometryOf(Lighting.DebugView);

    internal static DebugGeometry DebugGeometryOf(DebugView view) =>
        view switch { DebugView.Wireframe => DebugGeometry.Wireframe, DebugView.Overdraw => DebugGeometry.Overdraw, _ => DebugGeometry.None };

    // Builds and uploads the scene's GPU resources for the current debug view (a load, or a switch to or from a view that
    // needs other buffers or pipelines; the camera stays).
    private async Task LoadResourcesAsync(Scene scene, bool frameCamera)
    {
        (_frame, _resources) = (null, null);
        Lighting.AdvanceSky(0, exact: true, Quality.SkyQuality);
        if (!ReferenceEquals(Lighting.CurrentEnvironment, _uploadedEnvironment)) await ApplyEnvironmentAsync();
        _recorder?.Clear();
        await _executor.ClearAsync();
        var drawn = DrawnScene(scene, _options.Ground, out var bounds);

        var resources = new GpuResources(drawn, scene.Water, DebugGeometryOf(Lighting.DebugView), Quality.TerrainQuality);
        var frame = new FrameBuilder(drawn, resources, scene)
        {
            GpuTiming = _options.GpuTiming, Quality = Quality, GpuCulling = Quality.GpuCulling, GpuCullingThreshold = _options.GpuCullingThreshold,
        };
        frame.Sync();
        _uploaded = default;
        await UploadPendingAsync(resources);
        if (frameCamera) Camera.Frame(bounds);
        Scene = scene;
        (_frame, _resources) = (frame, resources);
        _budgetFrames = 0;
        CheckBudget();
    }

    /// <summary>Frames the camera on the current scene.</summary>
    public void FrameScene()
    {
        if (Scene is not null) Camera.Frame(Scene.ComputeBounds());
    }

    /// <summary>
    /// Raised on the first occurrence of each distinct diagnostic (WGSL messages, validation errors, device loss, texture,
    /// frame and environment failures). It can be raised before <see cref="LoadAsync"/> and from the frame loop: marshal to
    /// the UI thread before rendering. Reports that arrived before a handler was attached are in <see cref="Diagnostics"/>.
    /// </summary>
    public event Action<WebGpuDiagnostic>? Diagnostic
    {
        add => _callbacks.Value.Log.Raised += value;
        remove => _callbacks.Value.Log.Raised -= value;
    }

    /// <summary>The most recent distinct diagnostics, oldest first, with their repeat counts (at most 64).</summary>
    public IReadOnlyList<WebGpuDiagnostic> Diagnostics => _callbacks.Value.Log.Recent;

    /// <summary>
    /// The last scene pipeline compilations (at most eight, oldest first): one per shader-feature variant, with its time and
    /// whether it compiled in the background while frames kept drawing. Also the <c>graphics.pipelines.compile</c> histogram.
    /// </summary>
    public IReadOnlyList<PipelineCompilation> PipelineCompilations => _callbacks.Value.Compilations.Recent;

    internal void Report(WebGpuDiagnostic diagnostic) => _callbacks.Value.Log.Report(diagnostic);

    /// <summary>Adapter, draw calls, frame rate, packet size, the estimated GPU memory, the quality choices and render scale and, with <see cref="WebGpuViewOptions.GpuTiming"/>, GPU time per pass.</summary>
    public async ValueTask<WebGpuStats> StatsAsync()
    {
        var stats = await _executor.StatsAsync() with { Memory = Memory, Quality = Quality, RenderScale = RenderScale, CanvasScale = CanvasScale,
            ShadowPasses = _frame?.ShadowPasses ?? default, SkyEnvironments = Lighting.SkyEnvironments, SkyGenerationMs = Lighting.SkyGenerationMs,
            GpuCulledInstances = _frame?.CulledSets.Instances ?? 0, SkyFrameMs = Lighting.SkyFrameMs,
            Build = _frame?.BuildTimings ?? default, FrameMs = _frameMs, AsyncFrames = _asyncFrames,
            AsyncWaitMs = _asyncWaitMs, Rebuilds = _frame?.Rebuilds ?? 0, RebuildMs = _frame?.RebuildMs ?? 0,
            Wait = WaitTimings, Rebuild = _frame?.RebuildTimings ?? default, ScanMs = _frame?.ScanMs ?? 0 };
        CheckBudget();
        if (!_options.GpuTiming) return stats;
        // Raw (kind, nanoseconds) pairs of the last frames the executor read back, or null without timestamp queries.
        var raw = await _executor.TimingsAsync();
        var (total, passes) = GpuTimings.Aggregate(raw);
        if (total is { } gpu) WebGpuTelemetry.FrameGpu.Record(gpu);
        return stats with { GpuMs = total, Passes = passes };
    }

    /// <summary>
    /// Estimated GPU memory per category, computed in C# from the uploaded resources, the lighting sizes and the last canvas
    /// size (no JavaScript call). Measuring walks the resource lists: read it about once a second, not every frame.
    /// </summary>
    public GpuMemory Memory
    {
        get
        {
            // The gauges read it from the collector's thread.
            lock (_memory)
                return _memory.Estimate(_resources, _frame, _size.Width, _size.Height, _options.SampleCount, _options.ShadowMapSize,
                    _uploadedEnvironment is null ? GpuMemoryEstimator.NoEnvironmentBytes : _environmentBytes, _maxTextureDimension);
        }
    }

    string IRendererGauges.Kind => "browser";
    int IRendererGauges.Id => _id;
    long IRendererGauges.ResidentBytes => Memory.Total;
    int IRendererGauges.Draws => _frame?.LastDraws ?? 0;
    int IRendererGauges.Instances => _frame?.LastInstances ?? 0;

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        Live.Remove(_id);
        WebGpuTelemetry.Untrack(this);
        _recorder?.Cancel();
        _disposed = true;
        try
        {
            await _executor.DisposeAsync();
        }
        catch (JSDisconnectedException) { }
        _callbacks.Dispose();
    }

    /// <summary>
    /// The scene as drawn: the source roots followed by the renderer's helpers (the ground plane). Shared by every
    /// backend so they draw the same content.
    /// </summary>
    internal static Scene DrawnScene(Scene scene, bool ground, out BoundingBox bounds)
    {
        bounds = scene.ComputeBounds();
        var drawn = new Scene { Name = scene.Name };
        drawn.Nodes.AddRange(scene.Nodes);
        if (ground && !bounds.IsEmpty) drawn.Nodes.Add(Ground(bounds));
        return drawn;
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

    private byte[] BuildFrame(double seconds, int width, int height, bool full, double canvasScale = 1)
    {
        var render = SetSize(seconds, width, height, canvasScale);
        if (_frame is not { } frame) return [];
        (frame.RenderSize, frame.CanvasScale) = (render, _scale.CanvasRequest);
        // A capture starts with a packet that carries every object slot.
        full |= _recorder?.TakeFull() ?? false;
        var packet = WebGpuTelemetry.Build(frame, Camera, _aspect, Lighting, full);
        if (_recorder is not null) Record(width, height, full, packet);
        return packet.ToArray();
    }
}
