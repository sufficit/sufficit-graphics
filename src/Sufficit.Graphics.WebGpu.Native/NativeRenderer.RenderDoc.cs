namespace Sufficit.Graphics.WebGpu.Native;

public sealed partial class NativeRenderer
{
    private RenderDocApi? _renderDoc;
    private string? _renderDocReason;
    private bool _captureNext;

    /// <summary>RenderDoc's in-application API is available (see <see cref="NativeRendererOptions.RenderDocLibrary"/>).</summary>
    public bool RenderDocAvailable => _renderDoc is not null;

    /// <summary>The path of the last capture written by <see cref="CaptureNextFrame"/>, once that frame was rendered.</summary>
    public string? LastCapture { get; private set; }

    /// <summary>
    /// Captures the next <see cref="Render"/> or <see cref="Present"/> with RenderDoc into <paramref name="pathTemplate"/>
    /// (a path prefix; RenderDoc appends the frame number and <c>.rdc</c>). Turn <see cref="NativeRendererOptions.Labels"/>
    /// on to see object names and pass groups in the capture. Answers false, with the reason, when RenderDoc is not in
    /// the process; nothing else changes then.
    /// </summary>
    public bool CaptureNextFrame(string pathTemplate, out string? reason)
    {
        ArgumentException.ThrowIfNullOrEmpty(pathTemplate);
        if (_renderDoc is not { } api) { reason = _renderDocReason; return false; }
        api.SetCaptureFilePathTemplate(pathTemplate);
        (_captureNext, reason) = (true, null);
        return true;
    }

    // Must run before the WebGPU instance exists, so that RenderDoc hooks the graphics API Dawn uses.
    private static RenderDocApi? FindRenderDoc(NativeRendererOptions options, out string? reason) => RenderDocApi.Find(options.RenderDocLibrary, out reason);

    // Wraps one frame in a RenderDoc capture when one was asked for.
    private void Captured(Action frame)
    {
        if (!_captureNext || _renderDoc is not { } api) { frame(); return; }
        _captureNext = false;
        api.StartFrameCapture();
        try { frame(); }
        finally { if (api.EndFrameCapture()) LastCapture = api.LastCapture(); }
    }
}
