using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Metrics and traces of both renderers under <see cref="GraphicsTelemetry.Name"/>. Per-frame instruments have no tags and
/// record only while enabled (a listener subscribed), so steady frames allocate nothing either way.
/// </summary>
internal static class WebGpuTelemetry
{
    internal static ActivitySource Source { get; } = new(GraphicsTelemetry.Name);
    internal static Meter Meter { get; } = new(GraphicsTelemetry.Name);

    /// <summary>C# time to build one frame packet (culling, batching, lights, packet), in milliseconds.</summary>
    internal static Histogram<double> FrameBuild { get; } = Meter.CreateHistogram<double>("graphics.frame.build", "ms", "C# time to build a frame packet.");

    /// <summary>GPU time of a measured frame (sum of its timed passes), in milliseconds.</summary>
    internal static Histogram<double> FrameGpu { get; } = Meter.CreateHistogram<double>("graphics.frame.gpu", "ms", "GPU time of a frame, from timestamp queries.");

    /// <summary>Bytes of frame packets sent to an executor.</summary>
    internal static Counter<long> PacketBytes { get; } = Meter.CreateCounter<long>("graphics.packet.bytes", "By", "Frame packet bytes sent to the executor.");

    /// <summary>Bytes of textures (encoded), vertex streams and indices uploaded.</summary>
    internal static Counter<long> UploadBytes { get; } = Meter.CreateCounter<long>("graphics.uploads.bytes", "By", "Texture, vertex and index bytes uploaded.");

    /// <summary>Time to compile the scene pipelines of a shader-feature variant, tagged <c>background</c> (see <see cref="PipelineCompilation"/>).</summary>
    internal static Histogram<double> PipelineCompile { get; } = Meter.CreateHistogram<double>("graphics.pipelines.compile", "ms",
        "Time to compile the scene pipelines of a shader-feature variant.");

    /// <summary>Shadow passes per frame, tagged <c>cached</c> true (the map layer was reused) or false (drawn).</summary>
    internal static Counter<long> ShadowPasses { get; } = Meter.CreateCounter<long>("graphics.shadow.passes", null,
        "Shadow passes, drawn (cached=false) or reused from an earlier frame (cached=true).");

    // The tags, boxed once.
    private static readonly KeyValuePair<string, object?> CachedFalse = new("cached", false), CachedTrue = new("cached", true);

    /// <summary>Diagnostics reported, repeats included, tagged with their code.</summary>
    internal static Counter<long> Diagnostics { get; } = Meter.CreateCounter<long>("graphics.diagnostics", null, "Renderer diagnostics, by code.");

    // Live renderers read by the observable gauges; the gauges are evaluated only when a listener collects.
    private static readonly List<IRendererGauges> Renderers = [];

    /// <summary>Estimated resident GPU memory of each live renderer (<see cref="GpuMemory.Total"/>), in bytes.</summary>
    internal static ObservableGauge<long> ResidentMemory { get; } = Meter.CreateObservableGauge("graphics.memory.resident",
        () => Observe(static r => r.ResidentBytes), "By", "Estimated resident GPU memory per renderer.");

    /// <summary>Draw calls of the last frame of each live renderer.</summary>
    internal static ObservableGauge<long> Draws { get; } = Meter.CreateObservableGauge("graphics.draws",
        () => Observe(static r => r.Draws), null, "Draw calls of the last frame per renderer.");

    /// <summary>Instances drawn (after culling) in the last frame of each live renderer.</summary>
    internal static ObservableGauge<long> Instances { get; } = Meter.CreateObservableGauge("graphics.instances",
        () => Observe(static r => r.Instances), null, "Instances drawn in the last frame per renderer, after culling.");

    /// <summary>Adds a renderer to the gauges (until <see cref="Untrack"/>).</summary>
    internal static void Track(IRendererGauges renderer)
    {
        lock (Renderers) Renderers.Add(renderer);
    }

    internal static void Untrack(IRendererGauges renderer)
    {
        lock (Renderers) Renderers.Remove(renderer);
    }

    // One measurement per live renderer, tagged with its kind and id. A renderer changing under the collector is skipped
    // for that collection rather than failing it.
    private static IEnumerable<Measurement<long>> Observe(Func<IRendererGauges, long> read)
    {
        IRendererGauges[] live;
        lock (Renderers) live = [.. Renderers];
        var measurements = new List<Measurement<long>>(live.Length);
        foreach (var renderer in live)
        {
            long value;
            try { value = read(renderer); }
            catch (Exception e) when (e is InvalidOperationException or ArgumentException or IndexOutOfRangeException) { continue; }
            measurements.Add(new Measurement<long>(value, new KeyValuePair<string, object?>("renderer", renderer.Kind),
                new KeyValuePair<string, object?>("renderer.id", renderer.Id)));
        }
        return measurements;
    }

    /// <summary>Builds a frame packet, timing it when someone listens.</summary>
    internal static ArraySegment<byte> Build(FrameBuilder frame, OrbitCamera camera, float aspect, SceneLighting lighting, bool full)
    {
        if (!FrameBuild.Enabled && !PacketBytes.Enabled && !ShadowPasses.Enabled) return frame.BuildPacket(camera, aspect, lighting, full);
        var start = Stopwatch.GetTimestamp();
        var packet = frame.BuildPacket(camera, aspect, lighting, full);
        FrameBuild.Record(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        PacketBytes.Add(packet.Count);
        if (ShadowPasses.Enabled && frame.ShadowPasses is { Total: > 0 } passes)
        {
            if (passes.Rendered > 0) ShadowPasses.Add(passes.Rendered, CachedFalse);
            if (passes.Cached > 0) ShadowPasses.Add(passes.Cached, CachedTrue);
        }
        return packet;
    }

    internal static void Uploaded(long bytes)
    {
        if (bytes > 0 && UploadBytes.Enabled) UploadBytes.Add(bytes);
    }

    internal static void Reported(WebGpuDiagnosticCode code, int occurrences)
    {
        if (occurrences > 0 && Diagnostics.Enabled) Diagnostics.Add(occurrences, new KeyValuePair<string, object?>("code", code.ToString()));
    }
}
