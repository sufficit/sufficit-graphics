using System.Diagnostics;

namespace Sufficit.Graphics.WebGpu;

public sealed partial class WebGpuRenderer
{
    private static readonly Dictionary<int, WebGpuRenderer> Live = [];
    private static int _lastId;
    private readonly int _id;
    // A frame callback that did not finish synchronously; the asynchronous path awaits it instead of calling it again.
    private Task? _pendingCallback;
    // WebGpuStats.FrameMs and AsyncFrames.
    private double _frameMs;
    private long _asyncFrames;
    // WebGpuStats.AsyncWaitMs, and when the frame being awaited left the synchronous path (0: none).
    private double _asyncWaitMs;
    private long _asyncStarted;

    /// <summary>Packet of the last synchronous frame; valid until the next one is built.</summary>
    internal ArraySegment<byte> LastPacket { get; private set; }

    internal static WebGpuRenderer? Find(int id) => Live.GetValueOrDefault(id);

    private static int NextId() => ++_lastId;

    /// <summary>
    /// Runs one frame without awaiting anything. Returns the packet size, or -1 when something has to be awaited first
    /// (the frame callback, an environment or new scene resources): the executor then calls the asynchronous path.
    /// </summary>
    internal int TryFrame(double seconds, int width, int height, bool full, double canvasScale = 1, double gpuMs = 0)
    {
        var started = Stopwatch.GetTimestamp();
        var size = BuildSynchronously(seconds, width, height, full, canvasScale, gpuMs);
        if (size < 0)
        {
            _asyncFrames++;
            _asyncStarted = _waitMark = Stopwatch.GetTimestamp();
            // This frame already advanced: the asynchronous path must not run the application's callback again.
            _pendingCallback ??= Task.CompletedTask;
        }
        else if (size > 0) _frameMs = _frameMs * .9 + Stopwatch.GetElapsedTime(started).TotalMilliseconds * .1;
        return size;
    }

    // Everything the frame had to wait for is ready.
    private void EndAsyncWait()
    {
        if (_asyncStarted == 0) return;
        MarkWait(WaitStage.Other);
        _asyncWaitMs += Stopwatch.GetElapsedTime(_asyncStarted, _waitMark).TotalMilliseconds;
        _asyncStarted = 0;
    }

    private int BuildSynchronously(double seconds, int width, int height, bool full, double canvasScale, double gpuMs)
    {
        Scene?.Weather.Advance(seconds);
        Lighting.AdvanceSky(seconds, exact: false, Quality.SkyQuality);
        var callback = _callbacks.Value.Advance(seconds);
        if (!callback.IsCompletedSuccessfully)
        {
            _pendingCallback = callback.AsTask();
            return -1;
        }
        if (_replacingDevice) return 0;
        if (!ReferenceEquals(Lighting.CurrentEnvironment, _uploadedEnvironment)) return -1;
        if (_frame is not { } frame || _resources is not { } resources) return 0;
        if (NeedsRebuild) return -1;
        frame.Sync();
        if (HasPending(resources) && !TryUploadSynchronously(resources)) return -1;
        _scale.MeasureGpu(gpuMs);
        (frame.RenderSize, frame.CanvasScale) = (SetSize(seconds, width, height, canvasScale), _scale.CanvasRequest);
        // A capture starts with a packet that carries every object slot.
        full |= _recorder?.TakeFull() ?? false;
        LastPacket = WebGpuTelemetry.Build(frame, Camera, _aspect, Lighting, full);
        if (_recorder is not null) Record(width, height, full, LastPacket);
        return LastPacket.Count;
    }
}
