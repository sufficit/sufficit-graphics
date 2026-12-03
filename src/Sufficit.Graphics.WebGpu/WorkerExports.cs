using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Callbacks of the executor for a host without Blazor, keyed by renderer id: the same entry points the Blazor host
/// reaches through <see cref="WebGpuRenderer.Callbacks"/>.
/// </summary>
[SupportedOSPlatform("browser")]
internal static partial class WorkerExports
{
    // Packets built on the asynchronous path, read once by the host through AsyncPacket.
    private static readonly Dictionary<int, byte[]> Packets = [];

    /// <summary>Builds a frame on the asynchronous path. Returns the packet size; <see cref="AsyncPacket"/> reads it.</summary>
    [JSExport]
    internal static async Task<int> Frame(int renderer, double seconds, int width, int height, bool full, double canvasScale)
    {
        if (WebGpuRenderer.Find(renderer) is not { } owner) return 0;
        var packet = await owner.FrameCallbacks.OnFrame(seconds, width, height, full, canvasScale);
        Packets[renderer] = packet;
        return packet.Length;
    }

    /// <summary>The packet of the last <see cref="Frame"/>, valid until the next one.</summary>
    [JSExport]
    [return: JSMarshalAs<JSType.MemoryView>]
    internal static ArraySegment<byte> AsyncPacket(int renderer) => Packets.GetValueOrDefault(renderer) ?? [];

    [JSExport]
    internal static void RenderScaleChanged(int renderer, int sceneWidth, int sceneHeight, int canvasWidth, int canvasHeight, double pixelRatio, bool hostChanged) =>
        WebGpuRenderer.Find(renderer)?.FrameCallbacks.OnRenderScaleChanged(sceneWidth, sceneHeight, canvasWidth, canvasHeight, pixelRatio, hostChanged);

    [JSExport]
    internal static void Drag(int renderer, double dx, double dy) => WebGpuRenderer.Find(renderer)?.FrameCallbacks.OnDrag(dx, dy);

    [JSExport]
    internal static void Click(int renderer, double x, double y, int button) =>
        WebGpuRenderer.Find(renderer)?.FrameCallbacks.OnClick(x, y, button);

    [JSExport]
    internal static void Wheel(int renderer, double delta) => WebGpuRenderer.Find(renderer)?.FrameCallbacks.OnWheel(delta);

    [JSExport]
    internal static void Diagnostic(int renderer, string kind, string? message, string? detail, int resource, int line,
        int column, int count) =>
        WebGpuRenderer.Find(renderer)?.FrameCallbacks.OnDiagnostic(kind, message, detail, resource, line, column, count);

    [JSExport]
    [return: JSMarshalAs<JSType.Array<JSType.Number>>]
    internal static double[] Annotations(int renderer) => WebGpuRenderer.Find(renderer)?.FrameCallbacks.OnAnnotations() ?? [0];

    [JSExport]
    internal static string AnnotationNames(int renderer) => WebGpuRenderer.Find(renderer)?.FrameCallbacks.OnAnnotationNames() ?? "[]";

    internal static void Forget(int renderer) => Packets.Remove(renderer);
}
