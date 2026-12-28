namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Turns the raw timestamp facts of an executor into <see cref="PassTiming"/>s. Both executors time every render pass of
/// a frame when the packet asks for it (header word 38) and the device has <c>timestamp-query</c>; they resolve into a
/// ring of three readback buffers, map them without waiting, and keep completed frames as pairs of
/// (<see cref="RenderPassKind"/>, nanoseconds) in encoding order: the native executor the last one, the browser the last
/// <see cref="MeanFrames"/>, each behind a <see cref="FrameMark"/> pair. C# sums them by kind and averages the frames.
/// </summary>
internal static class GpuTimings
{
    /// <summary>Timestamp queries per frame: a begin and an end per pass, so 128 timed passes; later passes go untimed.</summary>
    internal const int QueryCapacity = 256;

    /// <summary>Readback buffers in flight; a frame finding none free is not timed.</summary>
    internal const int Ring = 3;

    /// <summary>Frames the browser averages: a multiple of the longest cascade interval, so each cascade weighs what it costs per frame.</summary>
    internal const int MeanFrames = 4 * CascadeShadows.MaxInterval;

    /// <summary>The kind of the pair that opens each frame when several are sent together.</summary>
    internal const int FrameMark = -1;

    /// <summary>Kinds sent to the executors at creation: their names (camel case in JSON) with the values decided here.</summary>
    internal static object PassKinds => new
    {
        CascadeShadow = (int)RenderPassKind.CascadeShadow, SpotShadow = (int)RenderPassKind.SpotShadow, PointShadow = (int)RenderPassKind.PointShadow,
        TransmissiveShadow = (int)RenderPassKind.TransmissiveShadow, Reflection = (int)RenderPassKind.Reflection, Opaque = (int)RenderPassKind.Opaque,
        SceneCopy = (int)RenderPassKind.SceneCopy, Transparent = (int)RenderPassKind.Transparent, Bloom = (int)RenderPassKind.Bloom,
        Output = (int)RenderPassKind.Output, AmbientOcclusion = (int)RenderPassKind.AmbientOcclusion, Culling = (int)RenderPassKind.Culling,
        Fog = (int)RenderPassKind.Fog,
    };

    /// <summary>Debug labels indexed by kind (see <see cref="PassTiming.Label"/>).</summary>
    internal static string[] PassLabels { get; } = Array.ConvertAll(Enum.GetValues<RenderPassKind>(), PassTiming.Label);

    /// <summary>
    /// Sums raw (kind, nanoseconds) pairs by kind, in kind order, and divides by the frames marked with <see cref="FrameMark"/>
    /// (none: one frame). A pass that runs every other frame thus counts half its time. Null input means "not supported".
    /// </summary>
    /// <returns>The total in milliseconds (null when unsupported or nothing was measured yet) and the passes.</returns>
    internal static (double? Total, IReadOnlyList<PassTiming> Passes) Aggregate(ReadOnlySpan<double> raw)
    {
        if (raw.Length < 2) return (null, []);
        var kinds = Enum.GetValues<RenderPassKind>();
        Span<double> ms = stackalloc double[kinds.Length];
        Span<int> counts = stackalloc int[kinds.Length];
        double total = 0;
        var frames = 0;
        for (var i = 0; i + 1 < raw.Length; i += 2)
        {
            var kind = (int)raw[i];
            if (kind == FrameMark) frames++;
            if ((uint)kind >= (uint)kinds.Length) continue;
            var value = Math.Max(0, raw[i + 1]) / 1e6;
            ms[kind] += value;
            counts[kind]++;
            total += value;
        }
        frames = Math.Max(1, frames);
        var passes = new List<PassTiming>();
        for (var k = 0; k < kinds.Length; k++)
            if (counts[k] > 0) passes.Add(new PassTiming(kinds[k], (counts[k] + frames - 1) / frames, ms[k] / frames));
        return (total / frames, passes);
    }

    /// <summary>The sum of raw (kind, nanoseconds) pairs in milliseconds, without allocating (metrics on every frame).</summary>
    internal static double Total(ReadOnlySpan<double> raw)
    {
        double total = 0;
        for (var i = 0; i + 1 < raw.Length; i += 2) total += Math.Max(0, raw[i + 1]);
        return total / 1e6;
    }
}
