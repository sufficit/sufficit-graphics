using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Synchronous frame entry points for the executor on WebAssembly. A frame costs two direct calls and no copy: the
/// executor reads the packet straight from the builder's buffer. Frames that have to wait (an asynchronous frame
/// callback, an upload) answer -1 and go through the asynchronous <see cref="WebGpuRenderer.Callbacks.OnFrame"/>.
/// </summary>
[SupportedOSPlatform("browser")]
internal static partial class FrameExports
{
    /// <summary>
    /// Advances the application and builds the frame. Returns the packet size in bytes, or -1 to take the asynchronous path.
    /// <paramref name="canvasScale"/> is the scale of the canvas backing store against its full pixel ratio (header word 45);
    /// <paramref name="gpuMs"/> is the GPU time of an earlier frame not reported before (0: none).
    /// </summary>
    [JSExport]
    internal static int Frame(int renderer, double seconds, int width, int height, bool full, double canvasScale, double gpuMs) =>
        WebGpuRenderer.Find(renderer)?.TryFrame(seconds, width, height, full, canvasScale, gpuMs) ?? 0;

    /// <summary>The packet built by the last <see cref="Frame"/>, pinned until the executor disposes the view.</summary>
    [JSExport]
    [return: JSMarshalAs<JSType.MemoryView>]
    internal static ArraySegment<byte> Packet(int renderer) => WebGpuRenderer.Find(renderer)?.LastPacket ?? default;

    /// <summary>
    /// Annotation placements for the camera of the last frame (see <see cref="WebGpuRenderer.LayoutAnnotations"/>). The
    /// executor calls it only while the view has an annotation overlay.
    /// </summary>
    [JSExport]
    [return: JSMarshalAs<JSType.MemoryView>]
    internal static ArraySegment<double> Annotations(int renderer) => WebGpuRenderer.Find(renderer)?.LayoutAnnotations() ?? default;
}
