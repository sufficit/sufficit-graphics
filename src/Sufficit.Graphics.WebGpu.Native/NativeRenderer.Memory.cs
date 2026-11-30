namespace Sufficit.Graphics.WebGpu.Native;

public sealed partial class NativeRenderer
{
    private readonly GpuMemoryEstimator _memory = new();
    // The device's maxTextureDimension2D (read whenever an executor is created).
    private int _maxTextureDimension = TextureSizeLimit.Default;
    private long _environmentBytes = GpuMemoryEstimator.NoEnvironmentBytes;
    // Size of the last rendered or presented frame, for the render-target estimate.
    private (int Width, int Height) _size;
    private readonly GpuMemoryBudget _budget = new(WebGpuDiagnosticSource.Native);
    // The first frame after a load allocates the shadow arrays it uses: check once more then.
    private int _budgetFrames;

    // Compares the estimate with NativeRendererOptions.MemoryBudget (an estimate walks the resource lists: only after a
    // load, uploads, a size change and the first frame).
    private void CheckBudget()
    {
        if (_options.MemoryBudget is not > 0) return;
        if (_budget.Check(Memory, _options.MemoryBudget) is { } diagnostic) _log.Report(diagnostic);
    }

    private void AfterFrame(bool resized, bool uploaded)
    {
        if (resized || uploaded || ++_budgetFrames == 1) CheckBudget();
    }

    /// <summary>
    /// Estimated GPU memory per category, computed in C# like <see cref="WebGpuRenderer.Memory"/> (same formulas, same
    /// executor allocations). Released resources are left out, although the native executor keeps their GPU objects until
    /// the next <see cref="Load"/>.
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

    // Observable gauges of WebGpuTelemetry (graphics.memory.resident, graphics.draws, graphics.instances).
    private static int _lastGaugeId;
    private readonly int _gaugeId;
    string IRendererGauges.Kind => "native";
    int IRendererGauges.Id => _gaugeId;
    long IRendererGauges.ResidentBytes => Memory.Total;
    int IRendererGauges.Draws => _frame?.LastDraws ?? 0;
    int IRendererGauges.Instances => _frame?.LastInstances ?? 0;
}
