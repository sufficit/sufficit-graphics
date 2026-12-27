using Microsoft.JSInterop;

namespace Sufficit.Graphics.WebGpu;

public sealed partial class WebGpuRenderer
{
    /// <summary>Entry points invoked by the JavaScript layer.</summary>
    public sealed class Callbacks(Func<double, ValueTask>? onFrame)
    {
        internal WebGpuRenderer? Owner { get; set; }

        // Lives with the callbacks so that reports arriving before the renderer object exists are kept.
        internal DiagnosticLog Log { get; } = new();

        // Pipeline compile times reported by the executor (the "pipelines" fact): not diagnostics, nothing went wrong.
        internal PipelineCompileLog Compilations { get; } = new();

        /// <summary>Advances the application and returns the frame packet.</summary>
        /// <param name="seconds">Elapsed time.</param>
        /// <param name="width">Canvas width in pixels.</param>
        /// <param name="height">Canvas height in pixels.</param>
        /// <param name="full">The executor lost object slots (dropped packet or new buffer): resend all of them.</param>
        /// <param name="canvasScale">The canvas backing store's scale against its full pixel ratio (below 1 after C# asked for a smaller canvas, header word 45).</param>
        [JSInvokable]
        public async ValueTask<byte[]> OnFrame(double seconds, int width, int height, bool full = false, double canvasScale = 1)
        {
            Owner?.MarkWait(WaitStage.Start);
            if (Owner?._pendingCallback is { } pending)
            {
                // The synchronous path already advanced this frame and found the callback still running.
                Owner._pendingCallback = null;
                await pending;
            }
            else
            {
                Owner?.Scene?.Weather.Advance(seconds);
                Owner?.Lighting.AdvanceSky(seconds, exact: false, Owner.Quality.SkyQuality);
                if (onFrame is not null) await onFrame(seconds);
            }
            Owner?.MarkWait(WaitStage.Callback);
            if (Owner is { _replacingDevice: true }) return [];
            // Environments assigned after LoadAsync (an HDR still downloading, a runtime switch) are uploaded here.
            if (Owner is { } owner && !ReferenceEquals(owner.Lighting.CurrentEnvironment, owner._uploadedEnvironment))
                await owner.ApplyEnvironmentAsync();
            Owner?.MarkWait(WaitStage.Environment);
            // The wireframe and overdraw views need their own buffers or pipelines: switching to or from them reloads.
            if (Owner is { NeedsRebuild: true, Scene: { } scene } rebuilt) await rebuilt.LoadResourcesAsync(scene, frameCamera: false);
            Owner?.MarkWait(WaitStage.Reload);
            // The scene is live: pick up added, removed or edited content and upload what it needs before drawing.
            if (Owner is { } live)
            {
                await live.SyncSceneAsync();
                live.EndAsyncWait();
            }
            // The device was lost while something above was uploading: this packet would refer to missing resources.
            if (Owner is { _replacingDevice: true }) return [];
            return Owner?.BuildFrame(seconds, width, height, full, canvasScale) ?? [];
        }

        /// <summary>Effective dimensions of the submitted frame, reported after releasing any borrowed packet.</summary>
        [JSInvokable]
        public void OnRenderScaleChanged(int sceneWidth, int sceneHeight, int canvasWidth, int canvasHeight, double pixelRatio, bool hostChanged)
        {
            if (Owner is { _disposed: false } owner)
                owner._appliedScale.Report(sceneWidth, sceneHeight, canvasWidth, canvasHeight, pixelRatio, hostChanged);
        }

        /// <summary>Pointer drag in pixels.</summary>
        [JSInvokable]
        public void OnDrag(double dx, double dy) => Owner?.Camera.Rotate((float)dx, (float)dy);

        // The application's frame callback, for the synchronous path.
        internal ValueTask Advance(double seconds) => onFrame?.Invoke(seconds) ?? ValueTask.CompletedTask;

        /// <summary>Click at a canvas position in [0, 1] (origin at the top left).</summary>
        [JSInvokable]
        public void OnClick(double x, double y, int button) => Owner?.Click(x, y, button);

        /// <summary>
        /// A raw fact from the executor (a WGSL message, an uncaptured error, device loss, a texture or frame failure). C#
        /// turns it into a <see cref="WebGpuDiagnostic"/>; see <see cref="BrowserDiagnosticFacts"/> for the kinds.
        /// </summary>
        /// <param name="kind">What happened.</param>
        /// <param name="message">The browser's message.</param>
        /// <param name="detail">Shader module, MIME type or device-lost reason.</param>
        /// <param name="resource">Texture id, or -1.</param>
        /// <param name="line">WGSL line (shader messages).</param>
        /// <param name="column">WGSL column (shader messages).</param>
        /// <param name="count">Occurrences so far (the executor forwards repeats at powers of two).</param>
        [JSInvokable]
        public void OnDiagnostic(string kind, string? message, string? detail = null, int resource = -1, int line = 0, int column = 0, int count = 1)
        {
            if (kind == "pipelines")
            {
                Compilations.Record(message, detail, line, column);
                return;
            }
            Log.Report(BrowserDiagnosticFacts.From(kind, message, detail, resource, line, column), count);
            if (kind == "device-lost") Owner?.DeviceLost();
        }

        /// <summary>Annotation placements for the last frame (asynchronous path; see <see cref="FrameExports"/>).</summary>
        [JSInvokable]
        public double[] OnAnnotations() => Owner?.LayoutAnnotations().ToArray() ?? [0];

        /// <summary>
        /// The annotation names as a JSON array, asked for when the version at the end of the placements changed (a host
        /// that builds its own label elements, such as the page of a renderer in a worker).
        /// </summary>
        [JSInvokable]
        public string OnAnnotationNames() => Owner?.AnnotationNames() ?? "[]";

        /// <summary>Wheel delta.</summary>
        [JSInvokable]
        public void OnWheel(double delta) => Owner?.Camera.Zoom((float)delta);
    }
}
