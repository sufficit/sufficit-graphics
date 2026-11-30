using Sufficit.Graphics.Assets;
using WebGpuSharp;
using WebGpuSharp.Marshalling;

namespace Sufficit.Graphics.WebGpu.Native;

/// <summary>
/// Renders a <see cref="Scene"/> offscreen through native WebGPU (Dawn over Vulkan, Metal or Direct3D 12). It is the
/// desktop counterpart of <see cref="WebGpuRenderer"/>: the same <see cref="FrameBuilder"/> packet, the same C# WGSL and
/// the same resource ids, replayed by a C# port of the browser executor instead of JavaScript.
/// </summary>
public sealed partial class NativeRenderer : IDisposable
{
    private readonly Instance _instance;
    private readonly Adapter _adapter;
    private readonly Device _device;
    private readonly NativeExecutor _executor;
    private readonly NativeRendererOptions _options;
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
        if (surface is not null) _surfaceFormat = SurfaceFormat(surface, adapter);
        var info = adapter.GetInfo();
        Adapter = string.Join(" | ", new[] { info.Vendor, info.Architecture, info.Device, info.Description, info.BackendType.ToString() }
            .Where(part => !string.IsNullOrWhiteSpace(part)));
        var log = _log;
        // Compressed texture formats are optional features: ask for the ones of the C# table the adapter has (KTX2).
        var features = CompressedTextureFormat.Preferred.Select(f => GpuEnums.FeatureOf(f.Feature)).Where(adapter.HasFeature).Distinct().ToList();
        // GPU timing is optional too: asked for only when the options want it and the adapter has it.
        if (options.GpuTiming && adapter.HasFeature(FeatureName.TimestampQuery)) features.Add(FeatureName.TimestampQuery);
        _device = adapter.RequestDeviceSync(new DeviceDescriptor
        {
            RequiredFeatures = features.ToArray(),
            DeviceLostCallback = (reason, message) =>
            {
                // Dispose destroys the device on purpose.
                if (reason != DeviceLostReason.Destroyed) log.Report(NativeDiagnosticFacts.DeviceLost(reason.ToString(), System.Text.Encoding.UTF8.GetString(message)));
            }
        });
        Lighting.ShadowMapSize = options.ShadowMapSize;
        NativeExecutor? executor = null;
        Scoped(() => executor = new NativeExecutor(_device, options.SampleCount, options.ShadowMapSize, _log));
        _executor = executor!;
        var transcoder = options.Ktx2Transcoder;
        if (transcoder is null && options.Ktx2TranscoderFactory is { } factory) transcoder = _ownedTranscoder = factory();
        _executor.Ktx2Transcoder = transcoder;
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

    /// <summary>Creates a renderer on the default adapter.</summary>
    /// <exception cref="NativeGpuUnavailableException">No native WebGPU library or no adapter.</exception>
    public static NativeRenderer Create(NativeRendererOptions? options = null) => Create(options, null);

    private static NativeRenderer Create(NativeRendererOptions? options, NativeWindowHandle? window)
    {
        options ??= new NativeRendererOptions();
        Instance instance;
        try { instance = WebGPU.CreateInstance() ?? throw new NativeGpuUnavailableException("Dawn returned no WebGPU instance."); }
        catch (DllNotFoundException e)
        {
            throw new NativeGpuUnavailableException(
                "The Dawn library could not be loaded. On Linux it needs libc++ (Debian and Ubuntu: apt install libc++1). " + e.Message, e);
        }
        var surface = window is { } handle ? CreateSurface(instance, handle) : null;
        Adapter adapter;
        try
        {
            adapter = instance.RequestAdapterSync(new RequestAdapterOptions
            {
                CompatibleSurface = surface!, ForceFallbackAdapter = options.ForceFallbackAdapter,
                PowerPreference = options.HighPerformance ? PowerPreference.HighPerformance : PowerPreference.LowPower
            });
        }
        catch (WebGPUException e) { throw new NativeGpuUnavailableException($"No WebGPU adapter: {e.Message}", e); }
        return new NativeRenderer(instance, adapter, options, surface);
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
        ArgumentNullException.ThrowIfNull(scene);
        (_frame, _resources) = (null, null);
        if (!_environmentUploaded || !ReferenceEquals(Lighting.Environment, _uploadedEnvironment)) ApplyEnvironment();
        _executor.Clear();
        var drawn = WebGpuRenderer.DrawnScene(scene, _options.Ground, out var bounds);
        var resources = new GpuResources(drawn, scene.Water);
        var frame = new FrameBuilder(drawn, resources, scene) { GpuTiming = _options.GpuTiming };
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
        try { UploadEnvironment(environment); }
        catch (Exception e)
        {
            _log.Report(NativeDiagnosticFacts.Environment(e));
            throw;
        }
    }

    // Load and Render apply SceneLighting.Environment without throwing: the failure is reported, and the environment is
    // not retried until it changes again.
    private void ApplyEnvironment()
    {
        try { SetEnvironment(Lighting.Environment); }
        catch (Exception) { }
    }

    private void UploadEnvironment(EnvironmentMap? environment)
    {
        Lighting.Environment = environment;
        (_uploadedEnvironment, _environmentUploaded) = (environment, true);
        if (environment is null)
        {
            Lighting.EnvironmentSH = null;
            Scoped(_executor.ClearEnvironment);
            return;
        }
        var upload = EnvironmentUpload.Prepare(environment);
        _environmentBytes = GpuMemoryEstimator.EnvironmentBytes(upload);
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
        byte[] pixels = [];
        Frame(width, height, seconds, () => pixels = _executor.ReadOutput());
        return new RenderedImage(Math.Max(1, width), Math.Max(1, height), pixels);
    }

    // Advances the weather, syncs the live scene, uploads what is new, builds and replays the packet, then runs
    // `finish` (a readback or a presentation) inside the same error scopes.
    private void Frame(int width, int height, double seconds, Action finish)
    {
        if (_frame is not { } frame || _resources is not { } resources) throw new InvalidOperationException("Load a scene before rendering.");
        Scene?.Weather.Advance(seconds);
        var (resized, uploaded) = (_size != (Math.Max(1, width), Math.Max(1, height)), _uploaded);
        _size = (Math.Max(1, width), Math.Max(1, height));
        if (!ReferenceEquals(Lighting.Environment, _uploadedEnvironment)) ApplyEnvironment();
        try
        {
            frame.Sync();
            Scoped(() =>
            {
                UploadPending(resources);
                _executor.Resize(width, height);
                var full = _executor.NeedFull;
                var packet = frame.BuildPacket(Camera, height > 0 ? (float)width / height : 1, Lighting, full);
                _executor.Execute(packet, full);
                finish();
            });
            AfterFrame(resized, uploaded != _uploaded);
        }
        catch (Exception e)
        {
            // The browser skips a failed frame and tries the next one; here the caller sees the exception as well.
            _log.Report(NativeDiagnosticFacts.Frame(e));
            throw;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _executor.Dispose();
        (_ownedTranscoder as IDisposable)?.Dispose();
        _surface?.Unconfigure();
        // The managed wrappers release their handles when collected; destroying the device frees its memory now.
        WebGPUMarshal.GetHandle(_device).Destroy();
        GC.KeepAlive(_adapter);
        GC.KeepAlive(_instance);
    }
}
