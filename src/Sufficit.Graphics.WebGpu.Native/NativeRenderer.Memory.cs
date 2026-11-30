namespace Sufficit.Graphics.WebGpu.Native;

public sealed partial class NativeRenderer
{
    private readonly GpuMemoryEstimator _memory = new();
    private long _environmentBytes = GpuMemoryEstimator.NoEnvironmentBytes;
    // Size of the last rendered or presented frame, for the render-target estimate.
    private (int Width, int Height) _size;

    /// <summary>
    /// Estimated GPU memory per category, computed in C# like <see cref="WebGpuRenderer.Memory"/> (same formulas, same
    /// executor allocations). Released resources are left out, although the native executor keeps their GPU objects until
    /// the next <see cref="Load"/>.
    /// </summary>
    public GpuMemory Memory => _memory.Estimate(_resources, _frame, Lighting, _size.Width, _size.Height, _options.SampleCount, _options.ShadowMapSize,
        _uploadedEnvironment is null ? GpuMemoryEstimator.NoEnvironmentBytes : _environmentBytes);
}
