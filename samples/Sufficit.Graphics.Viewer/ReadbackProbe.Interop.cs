using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

namespace Sufficit.Graphics.Viewer;

[SupportedOSPlatform("browser")]
internal static partial class ReadbackProbe
{
    private const string Module = "readback-probe";

    [JSImport("offscreenCanvas", Module)]
    private static partial JSObject OffscreenCanvas(int width, int height);

    [JSImport("messagePort", Module)]
    private static partial JSObject MessagePort();

    [JSImport("go", Module)]
    private static partial bool Go();

    [JSImport("publish", Module)]
    private static partial void Publish(string key, int width, int height, string format, [JSMarshalAs<JSType.MemoryView>] ArraySegment<byte> data);

    [JSImport("done", Module)]
    private static partial void Done(string json);
}
