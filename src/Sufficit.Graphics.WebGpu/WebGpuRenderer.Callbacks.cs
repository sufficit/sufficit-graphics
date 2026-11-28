using Microsoft.JSInterop;

namespace Sufficit.Graphics.WebGpu;

public sealed partial class WebGpuRenderer
{
    /// <summary>Entry points invoked by the JavaScript layer.</summary>
    public sealed class Callbacks(Func<double, ValueTask>? onFrame)
    {
        internal WebGpuRenderer? Owner { get; set; }

        /// <summary>Advances the application and returns the frame packet.</summary>
        [JSInvokable]
        public async ValueTask<byte[]> OnFrame(double seconds, int width, int height)
        {
            Owner?.Scene?.Weather.Advance(seconds);
            if (onFrame is not null) await onFrame(seconds);
            return Owner?.BuildFrame(width, height) ?? [];
        }

        /// <summary>Pointer drag in pixels.</summary>
        [JSInvokable]
        public void OnDrag(double dx, double dy) => Owner?.Camera.Rotate((float)dx, (float)dy);

        /// <summary>Wheel delta.</summary>
        [JSInvokable]
        public void OnWheel(double delta) => Owner?.Camera.Zoom((float)delta);
    }
}
