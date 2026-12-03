namespace Sufficit.Graphics.WebGpu;

public sealed partial class WebGpuRenderer
{
    private readonly AppliedRenderScaleTracker _appliedScale = new();

    /// <summary>The effective resolution of the last submitted frame, or null until the first submission.</summary>
    public RenderScaleChangedEventArgs? AppliedRenderScale => _appliedScale.Current;

    /// <summary>
    /// Reports the first submitted frame and subsequent changes to its effective resolution or density.
    /// A subscriber added after the first frame immediately receives the current state with reason Initial.
    /// The rendering worker raises this event in its own .NET runtime.
    /// </summary>
    public event Action<RenderScaleChangedEventArgs>? RenderScaleChanged
    {
        add => _appliedScale.Changed += value;
        remove => _appliedScale.Changed -= value;
    }
}
