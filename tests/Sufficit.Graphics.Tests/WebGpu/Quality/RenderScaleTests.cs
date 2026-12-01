using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

/// <summary>
/// C23: dynamic resolution steps the render scale from measured frame times, in whole steps, with hysteresis, and undoes a
/// step that did not make frames faster.
/// </summary>
public class RenderScaleTests
{
    private static readonly DynamicResolution Settings = new() { TargetFrameTime = 33.3, MinScale = .5f, MaxScale = 1, Step = .125f };

    // Feeds frames whose time follows the pixels drawn: cost(scale) = fixed + perPixel * scale².
    private static List<float> Run(RenderScale scale, int frames, double fixedMs, double fullMs)
    {
        var seen = new List<float>();
        for (var i = 0; i < frames; i++)
        {
            var s = scale.Scale;
            scale.Next((fixedMs + fullMs * s * s) / 1000, 800, 1200);
            if (seen.Count == 0 || seen[^1] != scale.Scale) seen.Add(scale.Scale);
        }
        return seen;
    }

    [Fact]
    public void WithoutSettingsTheCanvasSizeIsKept()
    {
        var scale = new RenderScale(null);
        Assert.Equal((800, 1200), scale.Next(.2, 800, 1200));
        Assert.Equal(1f, scale.Scale);
    }

    [Fact]
    public void ASlowFrameStepsDownUntilTheTargetHoldsAndStaysThere()
    {
        var scale = new RenderScale(Settings);
        // 70 ms at full resolution: 0.625 gives 2 + 68 * 0.39 = 28.6 ms, under the target; 0.75 gives 40 ms, too slow.
        var seen = Run(scale, 2000, 2, 68);
        Assert.Equal([1f, .875f, .75f, .625f], seen);
        Assert.Equal((500, 750), scale.Next(.0286, 800, 1200));
    }

    [Fact]
    public void AFastFrameStepsBackUp()
    {
        var scale = new RenderScale(Settings);
        Run(scale, 1000, 2, 100);
        Assert.Equal(.5f, scale.Scale);
        // The scene became cheap: the scale climbs back to the canvas resolution.
        Run(scale, 2000, 2, 10);
        Assert.Equal(1f, scale.Scale);
    }

    [Fact]
    public void AStepThatDoesNotHelpIsUndone()
    {
        var scale = new RenderScale(Settings);
        // Bound by something other than pixels (60 ms whatever the scale): one step down, undone, and no further during the
        // first back-off (C26: in milliseconds of frame time).
        var seen = Run(scale, (int)(RenderScale.BlockMs / 60) - 2, 60, 0);
        Assert.Equal([1f, .875f, 1f], seen);
    }

    [Fact]
    public void SizesComeOnlyFromWholeSteps()
    {
        var scale = new RenderScale(new DynamicResolution { TargetFrameTime = 10, MinScale = .3f, MaxScale = .9f, Step = .25f });
        var sizes = new HashSet<(int, int)>();
        for (var i = 0; i < 3000; i++) sizes.Add(scale.Next(.1 + (i % 7) * .01, 1000, 500));
        // Only 0.9, 0.65, 0.4 and the minimum 0.3 (the last step is clamped to it).
        Assert.Subset(new HashSet<(int, int)> { (900, 450), (650, 325), (400, 200), (300, 150) }, sizes);
    }

    [Fact]
    public void SteadyFramesAllocateNothing()
    {
        // The least of three runs (see CanvasScaleTests.CanvasChangesAllocateNothing).
        var least = long.MaxValue;
        for (var run = 0; run < 3; run++)
        {
            var scale = new RenderScale(Settings);
            Run(scale, 200, 2, 68);
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 1000; i++) scale.Next(.03 + (i % 3) * .01, 800, 1200);
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.Equal(0, least);
    }
}
