using WebGpuSharp;
using WebGpuSharp.Marshalling;

namespace Sufficit.Graphics.WebGpu.Native;

public sealed partial class NativeRenderer
{
    // Set by Dawn's device-lost callback (on its event thread); the next Load, Render or Present recreates the device.
    private volatile bool _lost;
    private int _losses;

    /// <summary>
    /// Attempts to recreate a lost device before <see cref="Render"/> or <see cref="Present"/> throws
    /// <see cref="NativeGpuUnavailableException"/>; 0 disables recovery. Default 3, waiting 0.25, 0.5, 1 s between them.
    /// </summary>
    public int DeviceRecoveryAttempts { get; set; } = 3;

    /// <summary>The device was lost and has not been recreated yet (the next frame tries). Reading it polls for a loss.</summary>
    public bool DeviceLost
    {
        get
        {
            if (!_lost && !_disposed) ProcessEvents();
            return _lost;
        }
    }

    // Test hook: destroys the device as a driver reset would lose it (the browser's equivalent is loseDevice()).
    internal void LoseDevice()
    {
        WebGPUMarshal.GetHandle(_device).Destroy();
        ProcessEvents();
    }

    // Detects a lost device by polling its lost future without waiting (once per frame and load; nothing is allocated).
    // WebGPUSharp 0.5.8 completes the future but never invokes DeviceDescriptor.DeviceLostCallback, so the reason is only
    // known when the callback does run (other versions or platforms); otherwise it is reported as unknown.
    private unsafe void ProcessEvents()
    {
        if (_lost || _disposed) return;
        var info = new FutureWaitInfo { Future = WebGPUMarshal.GetHandle(_device).GetLostFuture() };
        WebGPUMarshal.GetHandle(_instance).WaitAny(1, &info, 0);
        if (!info.Completed || _lost) return;
        _lost = true;
        _log.Report(NativeDiagnosticFacts.DeviceLost("Unknown", "the device's lost future completed"));
    }

    private static Adapter RequestAdapter(Instance instance, NativeRendererOptions options, Surface? surface)
    {
        try
        {
            return instance.RequestAdapterSync(new RequestAdapterOptions
            {
                CompatibleSurface = surface!, ForceFallbackAdapter = options.ForceFallbackAdapter,
                PowerPreference = options.HighPerformance ? PowerPreference.HighPerformance : PowerPreference.LowPower
            });
        }
        catch (WebGPUException e) { throw new NativeGpuUnavailableException($"No WebGPU adapter: {e.Message}", e); }
    }

    private Device CreateDevice(Adapter adapter)
    {
        var log = _log;
        // Compressed texture formats are optional features: ask for the ones of the C# table the adapter has (KTX2).
        var features = CompressedTextureFormat.Preferred.Select(f => GpuEnums.FeatureOf(f.Feature)).Where(adapter.HasFeature).Distinct().ToList();
        // GPU timing is optional too: asked for only when the options want it and the adapter has it.
        if (_options.GpuTiming && adapter.HasFeature(FeatureName.TimestampQuery)) features.Add(FeatureName.TimestampQuery);
        // Half precision too (the f16 scene module): asked for only when the options want it and the adapter has it.
        HalfPrecision = _options.HalfPrecision && adapter.HasFeature(FeatureName.ShaderF16);
        if (HalfPrecision) features.Add(FeatureName.ShaderF16);
        // GPU culling of large instance sets: indirect draws that start at a region of the instance list.
        GpuCulling = _options.GpuCulling && adapter.HasFeature(FeatureName.IndirectFirstInstance);
        if (GpuCulling) features.Add(FeatureName.IndirectFirstInstance);
        Device? created = null;
        created = adapter.RequestDeviceSync(new DeviceDescriptor
        {
            RequiredFeatures = features.ToArray(),
            DeviceLostCallback = (reason, message) =>
            {
                // Dispose destroys the device on purpose, and a replaced device is no longer this renderer's.
                if (_disposed || (created is not null && !ReferenceEquals(created, _device))) return;
                _lost = true;
                log.Report(NativeDiagnosticFacts.DeviceLost(reason.ToString(), System.Text.Encoding.UTF8.GetString(message)));
            }
        });
        return created;
    }

    private NativeExecutor CreateExecutor(IKtx2Transcoder? transcoder, IReadOnlyDictionary<string, string>? shaders = null)
    {
        NativeExecutor? executor = null;
        Scoped(() => executor = new NativeExecutor(_device, _options.SampleCount, _options.ShadowMapSize, _log, shaders ?? WgslSources.Resolve(_shaders, _options.SampleCount, HalfPrecision, _options.LocalShadowTaps, _fogSteps)) { Compilations = _compilations });
        executor!.Ktx2Transcoder = transcoder;
        _maxTextureDimension = (int)WebGPUMarshal.GetHandle(_device).GetLimits().MaxTextureDimension2D;
        executor.Labels = _options.Labels;
        return executor;
    }

    // Recreates the adapter, device and executor after a loss, then uploads every resource again; the environment follows
    // in the frame and the new executor asks for every object slot. Bounded attempts with back-off, a diagnostic per step.
    private void RecoverDevice()
    {
        var loss = ++_losses;
        var attempts = DeviceRecoveryAttempts;
        Exception? last = null;
        for (var attempt = 1; attempt <= attempts; attempt++)
        {
            Thread.Sleep(DeviceRecovery.Delay(attempt));
            _log.Report(DeviceRecovery.Recovering(WebGpuDiagnosticSource.Native, loss, attempt, attempts));
            try
            {
                var transcoder = _executor.Ktx2Transcoder;
                try { _executor.Dispose(); } catch (Exception) { }
                var adapter = RequestAdapter(_instance, _options, _surface);
                (_adapter, _device) = (adapter, CreateDevice(adapter));
                _lost = false;
                _executor = CreateExecutor(transcoder);
                (_configured, _uploaded, _uploadedEnvironment, _environmentUploaded) = (default, default, null, false);
                if (_resources is { } resources) Scoped(() => UploadPending(resources));
                _log.Report(DeviceRecovery.Restored(WebGpuDiagnosticSource.Native, loss, attempt));
                return;
            }
            catch (Exception e) when (e is WebGPUException or NativeGpuUnavailableException or InvalidOperationException) { last = e; }
        }
        _log.Report(DeviceRecovery.Failed(WebGpuDiagnosticSource.Native, loss, attempts, last?.Message));
        throw new NativeGpuUnavailableException($"The WebGPU device was lost and could not be recreated: {last?.Message}", last!);
    }
}
