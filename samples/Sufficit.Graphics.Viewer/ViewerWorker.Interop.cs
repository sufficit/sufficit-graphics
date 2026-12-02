using System.Runtime.InteropServices.JavaScript;

namespace Sufficit.Graphics.Viewer;

internal static partial class ViewerWorker
{
    // wwwroot/viewer-worker-bridge.js: posts to the page from the worker.
    private const string BridgeModule = "viewer-worker-bridge";

    [JSImport("status", BridgeModule)]
    private static partial void Status(string text, bool error);

    [JSImport("controls", BridgeModule)]
    private static partial void Controls(string json);

    [JSImport("overlay", BridgeModule)]
    private static partial void Overlay(string json);

    [JSImport("unavailable", BridgeModule)]
    private static partial void Unavailable(string message, string hint);

    [JSImport("done", BridgeModule)]
    internal static partial void Done(string json);

    [JSImport("download", BridgeModule)]
    private static partial void Download([JSMarshalAs<JSType.MemoryView>] ArraySegment<byte> data, string name);

    [JSImport("probe", BridgeModule)]
    private static partial Task<string> Probe();
}
