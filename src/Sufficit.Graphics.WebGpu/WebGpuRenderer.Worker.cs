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
    /// and forward input with <see cref="PointerAsync"/> and <see cref="WheelAsync"/>. Annotations are posted to the
    /// page with <see cref="SendAnnotations"/>; <see cref="DownloadCaptureAsync"/> is unavailable (use <see cref="CaptureAsync"/>).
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

    /// <summary>
    /// Posts the annotation placements to the page that owns the DOM, for a renderer in a worker (the page builds and
    /// moves the label elements). After each drawn frame the executor posts, with <c>postMessage</c> on
    /// <paramref name="target"/> (null: the worker's global scope, which the page receives on its <c>Worker</c> object):
    /// <list type="bullet">
    /// <item><c>{ sufficitGraphics: "annotation-names", renderer, version, names }</c> when the list of
    /// <see cref="Scene.Annotations"/> or a name changed (and once at the start), before any placement of that version;</item>
    /// <item><c>{ sufficitGraphics: "annotations", renderer, version, data }</c> when a placement changed: <c>data</c> is a
    /// <c>Float64Array</c> with the count n, then x and y (fractions of the canvas from its top left), depth and
    /// <see cref="AnnotationVisibility"/> per annotation, then the version.</item>
    /// </list>
    /// On the page, <c>receiveAnnotations(worker, canvas, layer)</c> from <c>sufficit-graphics-webgpu-annotations.js</c>
    /// builds one element per name in <c>layer</c> (or what its <c>create</c> option returns) and positions them over the
    /// canvas as <see cref="WebGpuView"/> does. C# projects the anchors (<see cref="Annotations"/>, the same layout as on the
    /// main thread); nothing is posted while the scene has no annotations and the view stands still.
    /// </summary>
    /// <param name="target">An object with <c>postMessage</c> (a <c>MessagePort</c>), or null for the worker's global scope.</param>
    [SupportedOSPlatform("browser")]
    public void SendAnnotations(JSObject? target = null)
    {
        if (_executor is not WorkerExecutorChannel worker)
            throw new InvalidOperationException("Annotations are posted only by a renderer created on a canvas without a page (CreateAsync(JSObject, ...)); WebGpuView renders its own overlay.");
        worker.AnnotationTarget(target);
    }

    /// <summary>Forwards a wheel delta to a canvas without DOM events (zooms when interactive).</summary>
    /// <param name="delta">Wheel delta.</param>
    public ValueTask WheelAsync(double delta) => _executor.WheelAsync(delta);
}
