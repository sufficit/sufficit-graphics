using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using System.Text.Json;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Viewer;

/// <summary>
/// The viewer's rendering worker (<c>worker=1</c>, checkpoint 4 of docs/activities/202612021321-worker-hosting.md). <c>wwwroot/viewer-worker.js</c>
/// boots this assembly's .NET runtime in a dedicated worker without Blazor and calls these exports: <see cref="Start"/> builds
/// the same <see cref="ViewerSession"/> the main-thread page builds from the same address, creates the renderer on the
/// transferred <c>OffscreenCanvas</c> through the library's worker host and posts the status line, the bar's controls, the
/// annotation labels (<see cref="WebGpuRenderer.SendAnnotations"/>) and pixels (<see cref="WebGpuRenderer.PostPixelsAsync"/>)
/// to the page. The page forwards size (<see cref="Resize"/>), input (<see cref="Pointer"/>, <see cref="Wheel"/>), the bar's
/// and the overlay's controls (<see cref="Command"/>) and chosen files (<see cref="File"/>).
/// </summary>
[SupportedOSPlatform("browser")]
internal static partial class ViewerWorker
{
    private static ViewerSession? _session;
    private static WebGpuRenderer? _renderer;
    private static HttpClient? _http;
    private static Scene? _loaded;
    private static bool _overlay;
    // The latest size from the page: it can arrive before the renderer exists.
    private static (double Width, double Height, double Ratio) _size;

    /// <summary>Starts the viewer on <paramref name="canvas"/> for the page at <paramref name="uri"/>.</summary>
    /// <param name="canvas">The transferred <c>OffscreenCanvas</c>.</param>
    /// <param name="uri">The page's address (its query chooses the scene and options).</param>
    /// <param name="baseUri">The page's base address (models, environments and the library's modules are relative to it).</param>
    /// <param name="width">Canvas width in CSS pixels.</param>
    /// <param name="height">Canvas height in CSS pixels.</param>
    /// <param name="ratio">The page's device pixel ratio.</param>
    [JSExport]
    internal static async Task Start(JSObject canvas, string uri, string baseUri, double width, double height, double ratio)
    {
        if (_size == default) _size = (width, height, ratio);
        await JSHost.ImportAsync(BridgeModule, new Uri(new Uri(baseUri), "viewer-worker-bridge.js").ToString());
        var session = new ViewerSession { Query = ViewerOptions.ParseQuery(uri) };
        _session = session;
        _overlay = session.Query.ContainsKey("stats");
        var options = new WebGpuViewOptions();
        ViewerOptions.Apply(options, session.Query);
        _http = new HttpClient { BaseAddress = new Uri(baseUri) };
        await session.InitializeAsync(_http, uri);
        PostStatus();
        PostControls();

        var availability = ProbeFacts(await Probe());
        WebGpuRenderer? renderer = null;
        if (availability.Available)
        {
            try { renderer = await WebGpuRenderer.CreateAsync(canvas, new Uri(new Uri(baseUri), WebGpuRenderer.WorkerHostModulePath).ToString(), options, FrameAsync); }
            catch (JSException e) { availability = WebGpuAvailability.StartFailed(e.Message); }
        }
        if (renderer is null)
        {
            Unavailable(availability);
            return;
        }
        _renderer = renderer;
        await renderer.ResizeAsync(_size.Width, _size.Height, _size.Ratio);
        // As WebGpuView: picks, a failed device recovery and diagnostics (those raised while it started included).
        renderer.Picked += session.Picked;
        renderer.RecoveryFailed += Unavailable;
        renderer.Diagnostic += session.Diagnosed;
        foreach (var early in renderer.Diagnostics) session.Diagnosed(early);
        session.Renderer = renderer;
        // readback=1: the pixel readback probe of tests/visual/readback.mjs, in this worker.
        if (session.Query.ContainsKey("readback")) _ = WorkerReadbackProbe.RunAsync(renderer, session);
        // shaders=<url>: WGSL hot reload from <url>/<name>.wgsl (ShaderPoller), as on the page.
        if (session.Query.GetValueOrDefault("shaders") is { Length: > 0 } shaderUrl) _ = ShaderPoller.RunAsync(_http, renderer, shaderUrl, () => !ReferenceEquals(_renderer, renderer));
        await session.ApplyAsync(renderer, _http);
        // Labels (annotations=1, demo=crowd&names=1) are placed by the page (receiveAnnotations in viewer-worker-page.js).
        renderer.SendAnnotations();
        await LoadIfChangedAsync();
    }

    /// <summary>The canvas's CSS size and the page's pixel ratio changed.</summary>
    [JSExport]
    internal static void Resize(double width, double height, double ratio)
    {
        _size = (width, height, ratio);
        _renderer?.ResizeAsync(width, height, ratio);
    }

    /// <summary>Pointer input on the canvas, in CSS pixels from its top left (<see cref="WebGpuRenderer.PointerAsync"/>).</summary>
    [JSExport]
    internal static void Pointer(string kind, double x, double y, int button, double width, double height) =>
        _renderer?.PointerAsync(kind switch { "down" => HostPointer.Down, "move" => HostPointer.Move, "up" => HostPointer.Up, _ => HostPointer.Cancel },
            x, y, button, width, height);

    /// <summary>A wheel delta on the canvas (<see cref="WebGpuRenderer.WheelAsync"/>).</summary>
    [JSExport]
    internal static void Wheel(double delta) => _renderer?.WheelAsync(delta);

    // The frame callback: the session advances its demos; each new status line (every half second) goes to the page. Steady
    // frames go through no async method (see ViewerSession.AdvanceAsync).
    private static ValueTask FrameAsync(double seconds) =>
        _session is { } session ? ViewerSession.WhenStatus(session.AdvanceAsync(seconds), StatusPosted) : default;

    private static readonly Action StatusPosted = () =>
    {
        PostStatus();
        if (_overlay && _session is { LastStats: { } stats, Renderer: { } renderer }) Overlay(WorkerOverlay.Write(stats, renderer));
    };

    // A new scene (a command or a file) is loaded as WebGpuView loads a new Scene instance.
    private static async Task LoadIfChangedAsync()
    {
        if (_renderer is not { } renderer || _session is not { Scene: { } scene } session || ReferenceEquals(scene, _loaded)) return;
        _loaded = scene;
        await renderer.LoadAsync(scene, session.FrameOnLoad);
        PostControls();
    }

    private static void PostStatus()
    {
        if (_session is { } session) Status(session.Error ?? session.Status ?? "", session.Error is not null);
    }

    private static void PostControls()
    {
        if (_session is { } session) Controls(WorkerControls.Of(session).Write());
    }

    private static void Unavailable(WebGpuAvailability availability)
    {
        _session?.Unavailable(availability);
        _renderer = null;
        Unavailable(availability.Message, availability.Hint);
    }

    // The executor's probe() facts (as WebGpuRenderer.ProbeAsync reads them on a page).
    private static WebGpuAvailability ProbeFacts(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        string? Text(string name) => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        return WebGpuAvailability.From(root.GetProperty("api").GetBoolean(), root.GetProperty("secure").GetBoolean(), root.GetProperty("adapter").GetBoolean(),
            Text("platform"), Text("userAgent"), Text("error"));
    }
}
