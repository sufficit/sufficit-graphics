using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Viewer;

/// <summary>
/// <c>worker=1&amp;readback=1</c>: the readback probe of <c>tests/visual/readback.mjs</c> inside the rendering worker. When the
/// page forwards its go flag (<see cref="ViewerWorker.ProbeGo"/>) it posts the output, a region and the linear scene to the
/// page with <see cref="WebGpuRenderer.PostPixelsAsync"/> (tags <c>main</c>, <c>region</c>, <c>linear</c>), measures what
/// steady frames allocate in this runtime with the status line held, then draws a raw texture and edits it in place
/// (<c>workerRaw</c>, as <see cref="ReadbackProbe"/>). The report goes to the page as <c>done</c>.
/// </summary>
[SupportedOSPlatform("browser")]
internal static class WorkerReadbackProbe
{
    private static volatile bool _go;

    internal static void Go() => _go = true;

    internal static async Task RunAsync(WebGpuRenderer renderer, ViewerSession session)
    {
        var report = new Dictionary<string, string>();
        try
        {
            while (!_go || session.Scene is null) await Task.Delay(100);
            var main = await renderer.PostPixelsAsync(tag: "main");
            var (w, h) = (main.Width, main.Height);
            await renderer.PostPixelsAsync(tag: "region", region: new PixelRegion(w / 4, h / 4, w / 2, h / 2));
            await renderer.PostPixelsAsync(tag: "linear", source: PixelSource.LinearScene);
            report["alloc"] = await ReadbackProbe.AllocationsAsync(session);
            report["workerRaw"] = await ReadbackProbe.RawTextureAsync(renderer);
        }
        catch (Exception e) { report["error"] = e.ToString(); }
        ViewerWorker.Done(ReadbackProbe.Json(report));
    }
}
