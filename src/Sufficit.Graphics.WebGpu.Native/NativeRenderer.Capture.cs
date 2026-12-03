namespace Sufficit.Graphics.WebGpu.Native;

public sealed partial class NativeRenderer
{
    // Present only while a capture is pending (CaptureAsync): every other frame pays a null check.
    private FrameRecorder? _recorder;

    /// <summary>
    /// Records the next <paramref name="frames"/> frames into a <see cref="FrameCapture"/> (<c>.sgcap</c>): the resources and
    /// environment the executor holds now, every executor call until then, and the frame packets (the first with every
    /// object slot). The task completes during the last of those <see cref="Render"/> or <see cref="Present"/> calls.
    /// Replay it with <see cref="Replay"/> or <c>sufficit-graphics replay</c>.
    /// </summary>
    public Task<FrameCapture> CaptureAsync(int frames = 1)
    {
        _recorder?.Cancel();
        var recorder = new FrameRecorder(frames, _options.SampleCount, _options.ShadowMapSize, "native", Adapter,
            _options.LocalShadowTaps, HalfPrecision, _fogSteps);
        recorder.Snapshot(_resources, _uploaded.Textures, _uploaded.Materials, _uploaded.Meshes, _uploaded.Pipelines,
            _uploadedEnvironment is { } environment ? EnvironmentUpload.Prepare(environment) : null, _maxTextureDimension);
        _recorder = recorder;
        return recorder.Completion;
    }

    /// <summary>
    /// Replays <paramref name="capture"/> headless on this renderer's device, in an executor of its own (the loaded scene
    /// is untouched), and returns its last frame. The executor compiles the shader modules the recording renderer used
    /// (<see cref="FrameCapture.SampleCount"/>, <see cref="FrameCapture.LocalShadowTaps"/>, <see cref="FrameCapture.HalfPrecision"/>, <see cref="FrameCapture.FogSteps"/>);
    /// a half-precision capture replays in full precision, with a warning, unless this renderer's device has
    /// <c>shader-f16</c> (<see cref="HalfPrecision"/>; create it with <see cref="NativeRendererOptions.HalfPrecision"/>).
    /// Diagnostics of the replay (validation errors, undecodable textures) go to <see cref="Diagnostics"/>.
    /// </summary>
    public RenderedImage Replay(FrameCapture capture)
    {
        ArgumentNullException.ThrowIfNull(capture);
        using var activity = WebGpuTelemetry.Source.StartActivity("graphics.replay");
        NativeExecutor? executor = null;
        try
        {
            NativeReplayTarget? target = null;
            var half = capture.HalfPrecision && HalfPrecision;
            if (capture.HalfPrecision && !half) _log.Report(NativeDiagnosticFacts.ReplayPrecision(Adapter));
            Scoped(() =>
            {
                // The modules the recording renderer decided at creation; WGSL overrides of this renderer still apply.
                executor = new NativeExecutor(_device, capture.SampleCount, capture.ShadowMapSize, _log,
                    WgslSources.Resolve(_shaders, capture.SampleCount, half, capture.LocalShadowTaps, capture.FogSteps)) { Ktx2Transcoder = _executor.Ktx2Transcoder };
                target = new NativeReplayTarget(executor, capture.Frames);
                capture.Replay(target);
            });
            var (width, height) = capture.LastFrameSize;
            return new RenderedImage(Math.Max(1, width), Math.Max(1, height), target!.Pixels);
        }
        finally { executor?.Dispose(); }
    }
}
