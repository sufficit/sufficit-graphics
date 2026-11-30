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

    /// <summary>Diagnostics reported, repeats included, tagged with their code.</summary>
    internal static Counter<long> Diagnostics { get; } = Meter.CreateCounter<long>("graphics.diagnostics", null, "Renderer diagnostics, by code.");

    /// <summary>Builds a frame packet, timing it when someone listens.</summary>
    internal static ArraySegment<byte> Build(FrameBuilder frame, OrbitCamera camera, float aspect, SceneLighting lighting, bool full)
    {
        if (!FrameBuild.Enabled && !PacketBytes.Enabled) return frame.BuildPacket(camera, aspect, lighting, full);
        var start = Stopwatch.GetTimestamp();
        var packet = frame.BuildPacket(camera, aspect, lighting, full);
        FrameBuild.Record(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        PacketBytes.Add(packet.Count);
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
