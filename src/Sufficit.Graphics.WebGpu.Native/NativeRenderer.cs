using Sufficit.Graphics.Assets;
using WebGpuSharp;
using WebGpuSharp.Marshalling;

namespace Sufficit.Graphics.WebGpu.Native;

/// <summary>
/// Renders a <see cref="Scene"/> offscreen through native WebGPU (Dawn over Vulkan, Metal or Direct3D 12). It is the
/// desktop counterpart of <see cref="WebGpuRenderer"/>: the same <see cref="FrameBuilder"/> packet, the same C# WGSL and
/// the same resource ids, replayed by a C# port of the browser executor instead of JavaScript.
/// </summary>
public sealed partial class NativeRenderer : IDisposable, IRendererGauges
{
    private readonly Instance _instance;
    // Replaced together when a lost device is recreated (see RecoverDevice).
    private Adapter _adapter;
    private Device _device;
    private NativeExecutor _executor;
    private readonly NativeRendererOptions _options;
    private readonly int _fogSteps, _fogScale;
    private readonly DiagnosticLog _log = new();
    private FrameBuilder? _frame;
    private GpuResources? _resources;
    private EnvironmentMap? _uploadedEnvironment;
    // How much of each resource list the executor already has.
    private (int Textures, int Materials, int Meshes, int Pipelines, int Morph) _uploaded;
    private bool _environmentUploaded;
    // A transcoder created from NativeRendererOptions.Ktx2TranscoderFactory belongs to this renderer.
    private readonly IKtx2Transcoder? _ownedTranscoder;
    private bool _disposed;

    private NativeRenderer(Instance instance, Adapter adapter, NativeRendererOptions options, Surface? surface)
    {
        (_instance, _adapter, _options, _surface) = (instance, adapter, options, surface);
        (_fogSteps, _fogScale) = (options.FogSteps, options.FogScale);
        if (surface is not null) _surfaceFormat = SurfaceFormat(surface, adapter);
        var info = adapter.GetInfo();
        Adapter = string.Join(" | ", new[] { info.Vendor, info.Architecture, info.Device, info.Description, info.BackendType.ToString() }
            .Where(part => !string.IsNullOrWhiteSpace(part)));
        _device = CreateDevice(adapter);
        Lighting.ShadowMapSize = options.ShadowMapSize;
        var transcoder = options.Ktx2Transcoder;
        if (transcoder is null && options.Ktx2TranscoderFactory is { } factory) transcoder = _ownedTranscoder = factory();
        _executor = CreateExecutor(transcoder);
        _gaugeId = Interlocked.Increment(ref _lastGaugeId);
        WebGpuTelemetry.Track(this);
    }

    /// <summary>Adapter description: vendor, architecture, device, driver and backend.</summary>
    public string Adapter { get; }
    /// <summary>Camera driven from C#.</summary>
    public OrbitCamera Camera { get; } = new();
    /// <summary>Lighting, shared settings with the browser renderer.</summary>
    public SceneLighting Lighting { get; } = new();
    /// <summary>Scene currently loaded.</summary>
    public Scene? Scene { get; private set; }
    /// <summary>
    /// The text of <see cref="Diagnostics"/>, oldest first: WGSL compiler messages, validation, out-of-memory and internal
    /// errors, device loss, texture, frame and environment failures. Kept for compatibility; prefer <see cref="Diagnostics"/>.
    /// </summary>
    public IReadOnlyList<string> Messages => _log.Messages;
    /// <summary>
    /// The most recent distinct diagnostics, oldest first, with their repeat counts (at most 64), using the codes of the
    /// browser renderer (<see cref="WebGpuDiagnosticCode"/>) and <see cref="WebGpuDiagnosticSource.Native"/>.
    /// </summary>
    public IReadOnlyList<WebGpuDiagnostic> Diagnostics => _log.Recent;

    /// <summary>
    /// The last scene pipeline compilations (at most eight, oldest first): one per shader-feature variant, with its time.
    /// A window (<see cref="Present"/>) compiles new variants in the background and keeps drawing, and prepares the
    /// variants the scene is likely to need; an offscreen <see cref="Render"/> compiles a missing variant before drawing.
    /// </summary>
    public IReadOnlyList<PipelineCompilation> PipelineCompilations => _compilations.Recent;

    // Compile times outlive executors replaced by device recovery or a shader reload.
    private readonly PipelineCompileLog _compilations = new();

    // Tests: a fixed render scale (header words 43 and 44), as dynamic resolution sends it in the browser.
    internal float RenderScale { get; set; } = 1;

    // Tests: offscreen frames that behave like a window's (background compilation, likely variants prepared).
    internal bool AsyncPipelines { get; set; }
    /// <summary>
    /// Raised on the first occurrence of each distinct diagnostic, on the thread that rendered (device loss may arrive on
    /// another thread).
    /// </summary>
    public event Action<WebGpuDiagnostic>? Diagnostic
    {
        add => _log.Raised += value;
        remove => _log.Raised -= value;
    }
    /// <summary>Draw calls of the last frame.</summary>
    public int Draws => _executor.Draws;

    /// <summary>The last frame's shadow passes, drawn and reused (<see cref="SceneLighting.ShadowMapCaching"/>).</summary>
    public ShadowPassCounts ShadowPasses => _frame?.ShadowPasses ?? default;

    /// <summary>Instances in sets culled on the GPU (<see cref="GpuCulling"/>), drawn or not, as <see cref="WebGpuStats.GpuCulledInstances"/>.</summary>
    public long GpuCulledInstances => _frame?.CulledSets.Instances ?? 0;

    /// <summary>Creates a renderer on the default adapter.</summary>
    /// <exception cref="NativeGpuUnavailableException">No native WebGPU library or no adapter.</exception>
    public static NativeRenderer Create(NativeRendererOptions? options = null) => Create(options, null);

    private static NativeRenderer Create(NativeRendererOptions? options, NativeWindowHandle? window)
    {
        options ??= new NativeRendererOptions();
        var renderDoc = FindRenderDoc(options, out var renderDocReason);
        Instance instance;
        try { instance = WebGPU.CreateInstance() ?? throw new NativeGpuUnavailableException("Dawn returned no WebGPU instance."); }
        catch (DllNotFoundException e)
        {
            throw new NativeGpuUnavailableException(
                "The Dawn library could not be loaded. On Linux it needs libc++ (Debian and Ubuntu: apt install libc++1). " + e.Message, e);
        }
        var surface = window is { } handle ? CreateSurface(instance, handle) : null;
        return new NativeRenderer(instance, RequestAdapter(instance, options, surface), options, surface) { _renderDoc = renderDoc, _renderDocReason = renderDocReason };
    }

    /// <summary>Creates a renderer, or answers why none is available (no native library or no adapter).</summary>
    public static bool TryCreate(out NativeRenderer? renderer, out string? reason, NativeRendererOptions? options = null)
    {
        try
        {
            renderer = Create(options);
            reason = null;
            return true;
        }
        catch (NativeGpuUnavailableException e)
        {
            (renderer, reason) = (null, e.Message);
            return false;
        }
    }

    /// <summary>
    /// Uploads <paramref name="scene"/>. As in the browser, the scene stays live: content added or edited afterwards is
    /// picked up by the next <see cref="Render"/>.
    /// </summary>
    public void Load(Scene scene, bool frameCamera = true)
    {
        using var activity = WebGpuTelemetry.Source.StartActivity("graphics.load");
        ArgumentNullException.ThrowIfNull(scene);
        (_frame, _resources) = (null, null);
        ProcessEvents();
        if (_lost && DeviceRecoveryAttempts > 0) RecoverDevice();
        foreach (var note in AssetDiagnostics.From(scene, WebGpuDiagnosticSource.Native)) _log.Report(note);
        if (AssetDiagnostics.MissingKtx2(scene, _executor.Ktx2Transcoder is not null, WebGpuDiagnosticSource.Native) is { } ktx2) _log.Report(ktx2);
        LoadResources(scene, frameCamera);
    }

    // The resources were built for another DebugGeometry (the wireframe and overdraw views need their own).
    private bool NeedsRebuild => _resources is { } resources && resources.Geometry != WebGpuRenderer.DebugGeometryOf(Lighting.DebugView);

    // Builds and uploads the scene's GPU resources for the current debug view (a load, or a switch to or from a view that
    // needs other buffers or pipelines; the camera stays). Mirrors WebGpuRenderer.LoadResourcesAsync.
    private void LoadResources(Scene scene, bool frameCamera)
    {
        (_frame, _resources) = (null, null);
        Lighting.AdvanceSky(0, exact: true, _options.SkyQuality);
        if (!_environmentUploaded || !ReferenceEquals(Lighting.CurrentEnvironment, _uploadedEnvironment)) ApplyEnvironment();
        _recorder?.Clear();
        _executor.Clear();
        var drawn = WebGpuRenderer.DrawnScene(scene, _options.Ground, out var bounds);
        var resources = new GpuResources(drawn, scene.Water, WebGpuRenderer.DebugGeometryOf(Lighting.DebugView), _options.TerrainQuality);
        var frame = new FrameBuilder(drawn, resources, scene)
        {
            GpuTiming = _options.GpuTiming, Quality = Quality, GpuCulling = GpuCulling, GpuCullingThreshold = _options.GpuCullingThreshold,
        };
        frame.Sync();
        _uploaded = default;
        Scoped(() => UploadPending(resources));
        if (frameCamera) Camera.Frame(bounds);
        Scene = scene;
        (_frame, _resources) = (frame, resources);
        _budgetFrames = 0;
        CheckBudget();
    }

    /// <summary>Replaces the image-based lighting (null disables it). C# prepares the data; the GPU prefilters it.</summary>
    /// <remarks>A failure is reported as <see cref="WebGpuDiagnosticCode.EnvironmentFailed"/> and rethrown; the previous lighting stays.</remarks>
    public void SetEnvironment(EnvironmentMap? environment)
    {
        Lighting.Environment = environment;
        UploadReported(Lighting.CurrentEnvironment);
    }

    // Uploads the environment the frame needs (a sky's generated map while SceneLighting.Sky is set); failures are reported.
    private void UploadReported(EnvironmentMap? environment)
    {
        try { UploadEnvironment(environment); }
        catch (Exception e)
        {
            _log.Report(NativeDiagnosticFacts.Environment(e));
            throw;
        }
    }

    // Load and Render apply the current environment (SceneLighting.Environment or the sky's) without throwing: the failure is
    // reported, and the environment is not retried until it changes again.
    private void ApplyEnvironment()
    {
        try { UploadReported(Lighting.CurrentEnvironment); }
        catch (Exception) { }
    }

    private void UploadEnvironment(EnvironmentMap? environment)
    {
        (_uploadedEnvironment, _environmentUploaded) = (environment, true);
        if (environment is null)
        {
            Lighting.EnvironmentSH = null;
            _recorder?.ClearEnvironment();
            Scoped(_executor.ClearEnvironment);
            return;
        }
        var upload = EnvironmentUpload.Prepare(environment);
        _environmentBytes = GpuMemoryEstimator.EnvironmentBytes(upload);
        _recorder?.Environment(upload);
        Scoped(() => _executor.CreateEnvironment(upload));
        Lighting.EnvironmentSH = upload.Irradiance;
        Lighting.EnvironmentMipLevels = upload.Roughness.Length;
    }

    /// <summary>Advances the weather, builds the frame packet, replays it and reads the image back.</summary>
    /// <param name="width">Image width in pixels.</param>
    /// <param name="height">Image height in pixels.</param>
    /// <param name="seconds">Elapsed time for the weather (wind, rain).</param>
    public RenderedImage Render(int width, int height, double seconds = 0)
    {
        using var activity = WebGpuTelemetry.Source.StartActivity("graphics.render");
        byte[] pixels = [];
        // An offscreen frame is exactly the one asked for: a pipeline variant that is not ready compiles before drawing.
        _executor.ExactPipelines = !AsyncPipelines;
        Frame(width, height, seconds, () => pixels = _executor.ReadOutput(), exact: true);
        _executor.ReportRenderScale(_appliedRenderScale);
        return new RenderedImage(Math.Max(1, width), Math.Max(1, height), pixels);
    }

    // Advances the weather, syncs the live scene, uploads what is new, builds and replays the packet, then runs
    // `finish` (a readback or a presentation) inside the same error scopes.
    private void Frame(int width, int height, double seconds, Action finish, bool exact = false)
    {
        // The wireframe and overdraw views need their own buffers or pipelines: switching to or from them reloads.
        if (NeedsRebuild && Scene is { } scene) LoadResources(scene, frameCamera: false);
        if (_frame is not { } frame || _resources is not { } resources) throw new InvalidOperationException("Load a scene before rendering.");
        ProcessEvents();
        if (_lost && DeviceRecoveryAttempts > 0) RecoverDevice();
        Scene?.Weather.Advance(seconds);
        // An offscreen frame is exact: a sky that moved generates its environment now, not after the throttle.
        Lighting.AdvanceSky(seconds, exact, _options.SkyQuality);
        var (resized, uploaded) = (_size != (Math.Max(1, width), Math.Max(1, height)), _uploaded);
        _size = (Math.Max(1, width), Math.Max(1, height));
        if (!ReferenceEquals(Lighting.CurrentEnvironment, _uploadedEnvironment)) ApplyEnvironment();
        try
        {
            frame.Sync();
            Captured(() => Scoped(() =>
            {
                UploadPending(resources);
                _executor.Resize(width, height);
                // A capture starts with a packet that carries every object slot.
                var full = _executor.NeedFull | (_recorder?.TakeFull() ?? false);
                frame.RenderSize = RenderScale < 1 ? (Math.Max(1, (int)MathF.Round(width * RenderScale)), Math.Max(1, (int)MathF.Round(height * RenderScale))) : default;
                var packet = WebGpuTelemetry.Build(frame, Camera, height > 0 ? (float)width / height : 1, Lighting, full);
                _executor.Execute(packet, full);
                if (_recorder is { } recorder && recorder.Frame(Math.Max(1, width), Math.Max(1, height), full, packet)) _recorder = null;
                finish();
            }));
            AfterFrame(resized, uploaded != _uploaded);
            if (WebGpuTelemetry.FrameGpu.Enabled && GpuMs is { } gpu) WebGpuTelemetry.FrameGpu.Record(gpu);
        }
        catch (Exception e)
        {
            // The browser skips a failed frame and tries the next one; here the caller sees the exception as well. Either
            // way the next packet resends everything the failed one may not have applied.
            _executor.RequestFull();
            _log.Report(NativeDiagnosticFacts.Frame(e));
            throw;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        WebGpuTelemetry.Untrack(this);
        _recorder?.Cancel();
        _executor.Dispose();
        (_ownedTranscoder as IDisposable)?.Dispose();
        _surface?.Unconfigure();
        // The managed wrappers release their handles when collected; destroying the device frees its memory now.
        WebGPUMarshal.GetHandle(_device).Destroy();
        GC.KeepAlive(_adapter);
        GC.KeepAlive(_instance);
    }
}
