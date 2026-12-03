using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

public sealed class RenderScaleChangedTests
{
    [Fact]
    public async Task OnlyNewlyAppliedSizesAndRatiosRaiseAnEvent()
    {
        await using var renderer = WebGpuRenderer.Create(new FakeExecutorChannel());
        var events = new List<RenderScaleChangedEventArgs>();
        renderer.RenderScaleChanged += events.Add;
        Assert.Null(renderer.AppliedRenderScale);

        var callbacks = renderer.FrameCallbacks;
        callbacks.OnRenderScaleChanged(640, 440, 640, 440, 2, true);
        callbacks.OnRenderScaleChanged(640, 440, 640, 440, 2, false);
        callbacks.OnRenderScaleChanged(480, 330, 640, 440, 2, false);
        callbacks.OnRenderScaleChanged(480, 330, 480, 330, 1.5, false);
        callbacks.OnRenderScaleChanged(560, 400, 560, 400, 1.5, true);
        callbacks.OnRenderScaleChanged(560, 400, 560, 400, 1, true);
        callbacks.OnRenderScaleChanged(560, 400, 560, 400, 1, true);

        RenderScaleChangedEventArgs[] expected = [
            new(640, 440, 640, 440, 2, RenderScaleChangeReason.Initial),
            new(480, 330, 640, 440, 2, RenderScaleChangeReason.DynamicResolution),
            new(480, 330, 480, 330, 1.5, RenderScaleChangeReason.DynamicResolution),
            new(560, 400, 560, 400, 1.5, RenderScaleChangeReason.Resize),
            new(560, 400, 560, 400, 1, RenderScaleChangeReason.Resize),
        ];
        Assert.Equal(expected, events);
        Assert.Equal(expected[^1], renderer.AppliedRenderScale);
    }

    [Fact]
    public async Task ANewSubscriberReceivesTheCurrentSizeOnceWithoutNotifyingExistingSubscribers()
    {
        await using var renderer = WebGpuRenderer.Create(new FakeExecutorChannel());
        var first = new List<RenderScaleChangedEventArgs>();
        var late = new List<RenderScaleChangedEventArgs>();

        renderer.RenderScaleChanged += first.Add;
        renderer.FrameCallbacks.OnRenderScaleChanged(320, 240, 640, 480, 2, true);
        renderer.FrameCallbacks.OnRenderScaleChanged(480, 360, 640, 480, 2, false);
        renderer.RenderScaleChanged += late.Add;

        Assert.Equal(new RenderScaleChangedEventArgs(480, 360, 640, 480, 2, RenderScaleChangeReason.Initial), Assert.Single(late));
        Assert.Equal(2, first.Count);
        renderer.RenderScaleChanged -= first.Add;
        renderer.FrameCallbacks.OnRenderScaleChanged(600, 400, 600, 400, 1, true);
        Assert.Equal(2, first.Count);
        Assert.Equal(RenderScaleChangeReason.Resize, late[1].Reason);
    }
}
