namespace Sufficit.Graphics.WebGpu.Native;

public sealed partial class NativeRenderer
{
    private readonly AppliedRenderScaleTracker _appliedRenderScale = new();

    /// <summary>The dimensions of the last rendered or presented frame. Native output sizes are physical pixels, with a pixel ratio of one.</summary>
    public RenderScaleChangedEventArgs? AppliedRenderScale => _appliedRenderScale.Current;

    /// <summary>Reports the initial applied resolution and later changes. A new subscriber receives the last resolution if available.</summary>
    public event Action<RenderScaleChangedEventArgs>? RenderScaleChanged
    {
        add => _appliedRenderScale.Changed += value;
        remove => _appliedRenderScale.Changed -= value;
    }
}
