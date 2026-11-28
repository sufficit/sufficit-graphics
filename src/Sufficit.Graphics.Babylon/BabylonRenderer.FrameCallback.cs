using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using Sufficit.Graphics.Assets;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Sufficit.Graphics.Babylon;

public sealed partial class BabylonRenderer
{
    /// <summary>Receives frame callbacks from JavaScript.</summary>
    public sealed class FrameCallback(Func<double, ValueTask>? onFrame)
    {
        /// <summary>Invoked by the render loop.</summary>
        [JSInvokable]
        public ValueTask OnFrame(double seconds) => onFrame?.Invoke(seconds) ?? ValueTask.CompletedTask;

        /// <summary>True when a callback is registered.</summary>
        [JSInvokable]
        public bool HasFrame() => onFrame is not null;
    }
}
