using Microsoft.JSInterop;

namespace Sufficit.Graphics.WebGpu;

public sealed partial class WebGpuRenderer
{
    // Present only while a capture is pending (CaptureAsync): every other frame pays a null check.
    private FrameRecorder? _recorder;
    private string _adapter = "webgpu";

    /// <summary>
    /// Records the next <paramref name="frames"/> frames into a <see cref="FrameCapture"/> (<c>.sgcap</c>): the resources and
    /// environment the executor holds now, every executor call until then, and the frame packets (the first with every
    /// object slot). Replay it without the application with <c>NativeRenderer.Replay</c> or <c>sufficit-graphics replay
    /// file.sgcap out.png</c>, so a user's broken frame becomes a reproducible test.
    /// </summary>
    public async Task<FrameCapture> CaptureAsync(int frames = 1)
    {
        _recorder?.Cancel();
        // The adapter name goes into the file header (one interop call per capture).
        try { _adapter = (await _executor.StatsAsync()).Adapter; }
        catch (JSException) { }
        var recorder = new FrameRecorder(frames, _options.SampleCount, _options.ShadowMapSize, "browser", _adapter,
            _options.LocalShadowTaps, _options.HalfPrecision, _options.FogSteps);
        recorder.Snapshot(_resources, _uploaded.Textures, _uploaded.Materials, _uploaded.Meshes, _uploaded.Pipelines,
            _uploadedEnvironment is { } environment ? EnvironmentUpload.Prepare(environment) : null, _maxTextureDimension);
        _recorder = recorder;
        return await recorder.Completion;
    }

    /// <summary>
    /// Records like <see cref="CaptureAsync"/> and lets the browser download the file as <paramref name="fileName"/>
    /// (the <c>&lt;WebGpuDiagnostics&gt;</c> overlay has a button for it).
    /// </summary>
    public async Task<FrameCapture> DownloadCaptureAsync(int frames = 1, string fileName = "frame" + FrameCapture.FileExtension)
    {
        var capture = await CaptureAsync(frames);
        await _executor.DownloadAsync(capture.ToArray(), fileName);
        return capture;
    }

    // Records a built packet while a capture is pending; the last frame completes it.
    private void Record(int width, int height, bool full, ReadOnlySpan<byte> packet)
    {
        if (_recorder is { } recorder && recorder.Frame(width, height, full, packet)) _recorder = null;
    }
}
