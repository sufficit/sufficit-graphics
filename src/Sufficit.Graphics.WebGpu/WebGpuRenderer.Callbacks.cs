using Microsoft.JSInterop;

namespace Sufficit.Graphics.WebGpu;

public sealed partial class WebGpuRenderer
{
    /// <summary>Entry points invoked by the JavaScript layer.</summary>
    public sealed class Callbacks(Func<double, ValueTask>? onFrame)
    {
        internal WebGpuRenderer? Owner { get; set; }

        /// <summary>Advances the application and returns the frame packet.</summary>
        /// <param name="seconds">Elapsed time.</param>
        /// <param name="width">Canvas width in pixels.</param>
        /// <param name="height">Canvas height in pixels.</param>
        /// <param name="full">The executor lost object slots (dropped packet or new buffer): resend all of them.</param>
        [JSInvokable]
        public async ValueTask<byte[]> OnFrame(double seconds, int width, int height, bool full = false)
        {
            if (Owner?._pendingCallback is { } pending)
            {
                // The synchronous path already advanced this frame and found the callback still running.
                Owner._pendingCallback = null;
                await pending;
            }
            else
            {
                Owner?.Scene?.Weather.Advance(seconds);
                if (onFrame is not null) await onFrame(seconds);
            }
            // Environments assigned after LoadAsync (an HDR still downloading, a runtime switch) are uploaded here.
            if (Owner is { } owner && !ReferenceEquals(owner.Lighting.Environment, owner._uploadedEnvironment))
                await owner.SetEnvironmentAsync(owner.Lighting.Environment);
            // The scene is live: pick up added, removed or edited content and upload what it needs before drawing.
            if (Owner is { } live) await live.SyncSceneAsync();
            return Owner?.BuildFrame(width, height, full) ?? [];
        }

        /// <summary>Pointer drag in pixels.</summary>
        [JSInvokable]
        public void OnDrag(double dx, double dy) => Owner?.Camera.Rotate((float)dx, (float)dy);

        // The application's frame callback, for the synchronous path.
        internal ValueTask Advance(double seconds) => onFrame?.Invoke(seconds) ?? ValueTask.CompletedTask;

        /// <summary>Click at a canvas position in [0, 1] (origin at the top left).</summary>
        [JSInvokable]
        public void OnClick(double x, double y, int button) => Owner?.Click(x, y, button);

        /// <summary>Wheel delta.</summary>
        [JSInvokable]
        public void OnWheel(double delta) => Owner?.Camera.Zoom((float)delta);
    }
}
