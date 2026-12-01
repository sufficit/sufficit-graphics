using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Microsoft.JSInterop;

namespace Sufficit.Graphics.WebGpu;

public sealed partial class WebGpuRenderer
{
    /// <summary>Default URL of the executor host module, relative to the page or worker that loads the app.</summary>
    public const string WorkerHostModulePath = "./_content/Sufficit.Graphics.WebGpu/sufficit-graphics-webgpu-host.js";

    // Callbacks of this renderer, for the worker exports.
    internal Callbacks FrameCallbacks => _callbacks.Value;

    /// <summary>
    /// Creates a renderer for a .NET WebAssembly runtime without Blazor, such as a dedicated worker drawing on an
    /// <c>OffscreenCanvas</c>. The canvas has no layout or DOM events: report its size with <see cref="ResizeAsync"/>
    /// and forward input with <see cref="PointerAsync"/> and <see cref="WheelAsync"/>. Annotations need a page and are
    /// not drawn; <see cref="DownloadCaptureAsync"/> is unavailable (use <see cref="CaptureAsync"/>).
    /// </summary>
    /// <param name="canvas">The canvas (usually an <c>OffscreenCanvas</c> transferred to the worker).</param>
    /// <param name="hostModuleUrl">URL of <c>sufficit-graphics-webgpu-host.js</c> as seen from the worker script.</param>
    /// <param name="options">Options.</param>
    /// <param name="onFrame">Called before each frame with elapsed seconds (advance animation here).</param>
    [SupportedOSPlatform("browser")]
    public static async Task<WebGpuRenderer> CreateAsync(JSObject canvas, string hostModuleUrl = WorkerHostModulePath,
        WebGpuViewOptions? options = null, Func<double, ValueTask>? onFrame = null)
    {
        options ??= new WebGpuViewOptions();
        await JSHost.ImportAsync(WorkerExecutorInterop.Module, hostModuleUrl);
        (options, var quality) = Decide(options, ParseAdapterFacts(await WorkerExecutorInterop.AdapterFacts()));
        var callbacks = DotNetObjectReference.Create(new Callbacks(onFrame));
        var id = NextId();
        // The executor may report diagnostics while it starts: the renderer must be findable before create() returns.
        var api = await WorkerExecutorInterop.Create(canvas, ExecutorOptionsJson.Write(options, id), id);
        var executor = new WorkerExecutorChannel(api);
        return new WebGpuRenderer(executor, callbacks, options, id, quality) { _maxTextureDimension = await executor.MaxTextureDimensionAsync() };
    }

    /// <summary>
    /// Reports the drawing size of a canvas without layout, in CSS pixels, and its pixel ratio. The executor owns the
    /// canvas backing size: it caps the ratio at <see cref="WebGpuViewOptions.MaxPixelRatio"/> and, under dynamic resolution,
    /// lowers it toward <see cref="DynamicResolution.MinPixelRatio"/> as C# asks (see <see cref="CanvasScale"/>). The page
    /// keeps the element's CSS size, so the compositor scales the canvas up.
    /// </summary>
    /// <param name="width">Width in CSS pixels.</param>
    /// <param name="height">Height in CSS pixels.</param>
    /// <param name="pixelRatio">Device pixels per CSS pixel.</param>
    public ValueTask ResizeAsync(double width, double height, double pixelRatio = 1) => _executor.ResizeAsync(width, height, pixelRatio);

    /// <summary>
    /// Forwards pointer input to a canvas without DOM events: a press and release without dragging is a click (picking),
    /// a drag orbits the camera when <see cref="WebGpuViewOptions.Interactive"/>.
    /// </summary>
    /// <param name="kind">The pointer event.</param>
    /// <param name="x">Horizontal position in CSS pixels from the canvas's left edge.</param>
    /// <param name="y">Vertical position in CSS pixels from the canvas's top edge.</param>
    /// <param name="button">Mouse button of a press.</param>
    /// <param name="width">Canvas width in CSS pixels (used by a release).</param>
    /// <param name="height">Canvas height in CSS pixels (used by a release).</param>
    public ValueTask PointerAsync(HostPointer kind, double x, double y, int button = 0, double width = 0, double height = 0) =>
        _executor.PointerAsync(kind switch
        {
            HostPointer.Down => "down",
            HostPointer.Move => "move",
            HostPointer.Up => "up",
            _ => "cancel",
        }, x, y, button, width, height);

    /// <summary>Forwards a wheel delta to a canvas without DOM events (zooms when interactive).</summary>
    /// <param name="delta">Wheel delta.</param>
    public ValueTask WheelAsync(double delta) => _executor.WheelAsync(delta);
}
