using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

/// <summary>
/// C24: once dynamic resolution has held a scale below the canvas, the reduction moves to the canvas backing store (header
/// word 45), clamped by the executor at its pixel ratio floor, and the canvas grows back at once when the scale outgrows it.
/// </summary>
public partial class CanvasScaleTests
{
    private static readonly DynamicResolution Settings = new() { TargetFrameTime = 33.3, MinScale = .5f, MaxScale = 1, Step = .125f };

    [Fact]
    public void AHeldScaleMovesToTheCanvas()
    {
        var scale = new RenderScale(Settings);
        // 2 + 100 * s² + 8 ms of output at the full canvas: the scale settles at 0.5 (2 + 25 + 8 = 35 ms, over the target).
        var executor = new Executor(scale, .5f, 2, 100, 8);
        executor.Frames(400);
        Assert.Equal(.5f, scale.Scale);
        Assert.Equal(.5f, scale.CanvasRequest);
        Assert.Equal(.5f, executor.Applied);
        // The canvas now has the scene's resolution: the render targets are the canvas size, the output pass runs on a quarter.
        Assert.Equal(1f, scale.TargetScale);
        Assert.Equal((400, 600), executor.Render);
    }

    [Fact]
    public void TheCanvasWaitsUntilTheScaleHasHeld()
    {
        var scale = new RenderScale(Settings);
        var executor = new Executor(scale, .5f, 2, 68, 0);
        // A few frames after the first step down the canvas is still full and the render targets carry the reduction.
        executor.Frames(RenderScale.Warmup + RenderScale.Settle + 5);
        Assert.Equal(.875f, scale.Scale);
        Assert.Equal(1f, scale.CanvasRequest);
        Assert.Equal((700, 1050), executor.Render);
    }

    [Fact]
    public void TheFloorKeepsTheRestOnTheRenderTargets()
    {
        var scale = new RenderScale(Settings);
        // The executor stops at three quarters of the full ratio (minPixelRatio 1.5 on a ratio of 2).
        var executor = new Executor(scale, .75f, 2, 100, 0);
        executor.Frames(600);
        Assert.Equal(.5f, scale.Scale);
        Assert.Equal(.75f, executor.Applied);
        Assert.Equal((400, 600), executor.Render);
        Assert.Equal(2f / 3, scale.TargetScale, 3);
    }

    [Fact]
    public void AFloorBelowHalfGoesPastTheCanvasOntoTheRenderTargets()
    {
        // C25: MinScale 0.25 on a canvas whose floor is half its full ratio (minPixelRatio 1 on a ratio of 2).
        var settings = new DynamicResolution { TargetFrameTime = 33.3, MinScale = .25f, MaxScale = 1, Step = .125f };
        var quality = RenderQualityDecision.Decide(new WebGpuViewOptions { Mobile = new MobileQuality { DynamicResolution = settings } }, "arm bifrost", null);
        Assert.Equal(.25f, quality.DynamicResolution!.MinScale);
        Assert.Contains("dynamic 25-100%", quality.Summary, StringComparison.Ordinal);
        var scale = new RenderScale(quality.DynamicResolution);
        // 2 + 270 * s² ms: 0.5 takes 69.5 ms and 0.375 40 ms, still over the target; 0.25 gives 18.9 ms.
        var executor = new Executor(scale, .5f, 2, 270, 0);
        executor.Frames(1500);
        Assert.Equal(.25f, scale.Scale);
        Assert.Equal(.5f, executor.Applied);                 // the canvas stops at its floor
        Assert.Equal(.5f, scale.TargetScale);                // and the render targets take the rest
        Assert.Equal((200, 300), executor.Render);
        Assert.Equal(1, executor.Resizes);
    }

    [Fact]
    public void AStepUpBeyondTheCanvasRaisesItAtOnce()
    {
        var scale = new RenderScale(Settings);
        var executor = new Executor(scale, .5f, 2, 100, 4);
        executor.Frames(400);
        Assert.Equal(.5f, executor.Applied);
        // The scene became cheap: the scale climbs back and the canvas follows every step up, up to the full ratio.
        executor.Cost(5);
        executor.Frames(1500);
        Assert.Equal(1f, scale.Scale);
        Assert.Equal(1f, executor.Applied);
        Assert.Equal((800, 1200), executor.Render);
        Assert.Equal(1f, scale.CanvasRequest);
    }

    [Fact]
    public void ASteadySceneResizesTheCanvasOnce()
    {
        var scale = new RenderScale(Settings);
        var executor = new Executor(scale, .5f, 2, 100, 8);
        executor.Frames(3000);
        Assert.Equal(1, executor.Resizes);
    }

    [Fact]
    public void WithoutDynamicResolutionTheCanvasIsNeverReduced()
    {
        var scale = new RenderScale(null);
        Assert.Equal((800, 1200), scale.Next(.2, 800, 1200));
        Assert.Equal((1f, 1f), (scale.CanvasRequest, scale.CanvasScale));
    }

    [Fact]
    public void CanvasChangesAllocateNothing()
    {
        // The least of three runs, as FrameAllocationTests: the runtime allocates now and then on the calling thread (a
        // tiering worker started on a slow CI machine), which a per-frame allocation would not escape.
        var least = long.MaxValue;
        for (var run = 0; run < 3; run++)
        {
            var scale = new RenderScale(Settings);
            var executor = new Executor(scale, .5f, 2, 100, 8);
            executor.Frames(50);
            var before = GC.GetAllocatedBytesForCurrentThread();
            executor.Frames(1000);
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.Equal(0, least);
    }
}
