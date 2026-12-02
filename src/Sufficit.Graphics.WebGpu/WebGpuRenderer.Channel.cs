using Microsoft.JSInterop;

namespace Sufficit.Graphics.WebGpu;

public sealed partial class WebGpuRenderer
{
    /// <summary>
    /// A renderer over any executor channel, with the quality decided for an unknown adapter. Tests drive the C# frame path
    /// (<see cref="TryFrame"/>, which <see cref="FrameExports"/> calls on a page and in a worker) with a fake executor.
    /// </summary>
    internal static WebGpuRenderer Create(ExecutorChannel executor, WebGpuViewOptions? options = null, Func<double, ValueTask>? onFrame = null)
    {
        var (applied, quality) = Decide(options ?? new WebGpuViewOptions(), null);
        return new WebGpuRenderer(executor, DotNetObjectReference.Create(new Callbacks(onFrame)), applied, NextId(), quality);
    }
}
