namespace Sufficit.Graphics.WebGpu.Native;

public sealed partial class NativeRenderer
{
    /// <summary>
    /// The device measures pass times: <see cref="NativeRendererOptions.GpuTiming"/> is on and the adapter has timestamp
    /// queries.
    /// </summary>
    public bool GpuTimingSupported => _executor.TimingSupported;

    /// <summary>
    /// GPU time of the last frame read back (the sum of its timed passes) in milliseconds, or null without
    /// <see cref="GpuTimingSupported"/> or before the first result. Readbacks are not awaited, so a window renderer sees
    /// a frame from a few presents ago; <see cref="Render"/> waits for its own output, so its timing is usually its own.
    /// </summary>
    public double? GpuMs
    {
        get
        {
            Span<double> raw = stackalloc double[GpuTimings.QueryCapacity];
            var length = _executor.CopyTimings(raw);
            return length == 0 ? null : GpuTimings.Total(raw[..length]);
        }
    }

    /// <summary>GPU time per pass kind of the same frame as <see cref="GpuMs"/>, in kind order (empty without one).</summary>
    public IReadOnlyList<PassTiming> Passes
    {
        get
        {
            Span<double> raw = stackalloc double[GpuTimings.QueryCapacity];
            var length = _executor.CopyTimings(raw);
            return GpuTimings.Aggregate(raw[..length]).Passes;
        }
    }
}
