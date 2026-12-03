namespace Sufficit.Graphics.WebGpu;

/// <summary>Publishes effective output changes, retaining the last state for late subscribers and executor recovery.</summary>
internal sealed class AppliedRenderScaleTracker
{
    private event Action<RenderScaleChangedEventArgs>? _changed;

    public RenderScaleChangedEventArgs? Current { get; private set; }

    public event Action<RenderScaleChangedEventArgs>? Changed
    {
        add
        {
            _changed += value;
            if (Current is { } current) value?.Invoke(current with { Reason = RenderScaleChangeReason.Initial });
        }
        remove => _changed -= value;
    }

    public void Report(int sceneWidth, int sceneHeight, int canvasWidth, int canvasHeight, double pixelRatio, bool hostChanged)
    {
        var reason = RenderScaleChangeReason.Initial;
        if (Current is { } previous)
        {
            if (previous.SceneWidth == sceneWidth && previous.SceneHeight == sceneHeight &&
                previous.CanvasWidth == canvasWidth && previous.CanvasHeight == canvasHeight && previous.PixelRatio == pixelRatio) return;
            reason = hostChanged ? RenderScaleChangeReason.Resize : RenderScaleChangeReason.DynamicResolution;
        }
        var state = new RenderScaleChangedEventArgs(sceneWidth, sceneHeight, canvasWidth, canvasHeight, pixelRatio, reason);
        Current = state;
        _changed?.Invoke(state);
    }
}
