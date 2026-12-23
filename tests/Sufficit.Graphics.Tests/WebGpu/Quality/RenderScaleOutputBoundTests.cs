using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

/// <summary>
/// Dynamic resolution when the output pass, which runs at the canvas size, takes most of the frame. Shrinking only the
/// scene gains nothing there, so a step down must be judged with the canvas following before it is undone.
/// </summary>
public class RenderScaleOutputBoundTests
{
    private static DynamicResolution Settings(float step) => new() { TargetFrameTime = 25, MinScale = .5f, MaxScale = 1, Step = step };

    [Theory]
    [InlineData(.0625f, 1)]
    [InlineData(.0625f, 2)]
    [InlineData(.0625f, 3)]
    [InlineData(.125f, 1)]
    [InlineData(.125f, 2)]
    public void AFrameBoundByTheOutputPassShrinksTheCanvas(float step, int seed)
    {
        // Measured on an Intel gen-9 GPU: output 68.6 ms and scene 14.6 ms at the full canvas (11.6 fps).
        var scale = new RenderScale(Settings(step));
        var model = new FrameTimeModel(scale, 3, 14.6, 68.6, .32f, seed) { Noise = .05 };
        model.Frames(600);
        Assert.Equal((.5f, .5f), (scale.Scale, model.Applied));
        Assert.True(model.Cost(scale.Scale, model.Applied) < 25);
    }

    [Fact]
    public void AFrameBoundByNeitherPassReturnsToTheFullCanvas()
    {
        var scale = new RenderScale(Settings(.0625f));
        var model = new FrameTimeModel(scale, 60, 1, 1, .32f) { Noise = .05 };
        var full = 0;
        for (var i = 0; i < 3000; i++)
        {
            model.Frames(1);
            if (model.Applied == 1) full++;
            Assert.True(scale.Scale >= .9375f);
        }
        Assert.True(full > 2400, $"full canvas in {full} of 3000 frames");
    }

    [Fact]
    public void ACanvasHeldAtItsFloorStillUndoesTheUselessStep()
    {
        var scale = new RenderScale(Settings(.0625f));
        var model = new FrameTimeModel(scale, 3, 14.6, 68.6, 1) { Noise = .05 };
        // The step, its window, the wait for the canvas; well inside the first back-off.
        model.Frames(2 * (RenderScale.Warmup + RenderScale.Settle) + RenderScale.Warmup + 20);
        Assert.Equal((1f, 1f), (scale.Scale, scale.CanvasRequest));
        Assert.True(scale.Floor >= 0);
    }
}
