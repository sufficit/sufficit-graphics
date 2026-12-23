using Sufficit.Graphics.WebGpu;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

/// <summary>
/// C26: dynamic resolution against a synthetic GPU-bound device (<see cref="FrameTimeModel"/>, deterministic noise). A stall
/// right after a resize no longer makes a useful step look useless (C25 then held the larger scale for 600 frames and the
/// retry met the same stall), a useless step is retried with a bounded back-off and re-armed when frames change, and the
/// controller converges to the same scale from above and below, does not oscillate and recovers after a transient spike.
/// </summary>
public class RenderScaleConvergenceTests(ITestOutputHelper output)
{
    private static readonly DynamicResolution Settings = new() { TargetFrameTime = 33.3, MinScale = .5f, MaxScale = 1, Step = .125f };

    // Pure pixel cost of 70 ms at the full canvas: 0.625 takes 27.3 ms (holds 30 fps), 0.75 takes 39.4 (over the 38.3 that
    // steps down) and 0.5 takes 17.5 (predicted 27.3 at 0.625, under the 28.3 that steps up): 0.625 from both directions.
    private const double Pixels = 70;

    // The phone's lights demo, roughly: 9 ms of fixed passes, 72 ms of scene and 10 ms of output pass at the full canvas, a
    // canvas floor of half the full ratio. Only 0.5 holds 30 fps (37 ms, 29.5 once the canvas follows).
    private static FrameTimeModel Phone(RenderScale scale, int seed = 1) => new(scale, 9, 72, 10, .5f, seed);

    private void Log(List<(int Frame, float Scale)> seen) => output.WriteLine(string.Join(", ", seen.Select(c => $"{c.Frame}:{c.Scale}")));

    [Theory]
    [InlineData(5, 150)]
    [InlineData(5, 100)]
    [InlineData(6, 250)]
    [InlineData(1, 250)]
    public void AStallAfterAResizeDoesNotHoldALargerScale(int stallFrame, double stallMs)
    {
        var scale = new RenderScale(Settings);
        // Every new render size stalls one frame (frame 5 is the first one measured after the 4 ignored): C25 averaged it
        // at full weight, undid the useful step 1 -> 0.875, held 1 for 600 frames and met the same stall on every retry.
        var model = Phone(scale);
        (model.StallMs, model.StallFrame) = (stallMs, stallFrame);
        var seen = new List<(int Frame, float Scale)>();
        model.Frames(900, seen);
        Log(seen);
        Assert.Equal(.5f, scale.Scale);
        Assert.Equal([.875f, .75f, .625f, .5f], seen.Select(c => c.Scale));
        Assert.True(seen[^1].Frame < 150, $"reached 0.5 at frame {seen[^1].Frame}");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void FramesQuantizedByTheDisplayAreJudgedByTheirMean(int seed)
    {
        // The phone's helmet at 60 Hz: 6 ms fixed and 72 ms of scene at the full canvas, 8 ms of output (24 ms at 0.5 once
        // the canvas follows, presented as 16.7 and 33.3 ms intervals). A median of such intervals reads 16.7 ms when most
        // are short and predicts 26 ms at 0.625, a step up into 34 ms frames (seen on the phone with the first C26 build);
        // the trimmed mean predicts 37.5 ms and holds 0.5. Steps up read 60 frames: 20 such intervals are too noisy.
        var scale = new RenderScale(Settings);
        var model = new FrameTimeModel(scale, 6, 72, 8, .5f, seed) { VsyncMs = 1000.0 / 60, StallMs = 150, StallFrame = 5 };
        model.Frames(600);
        Assert.Equal(.5f, scale.Scale);
        var seen = new List<(int Frame, float Scale)>();
        model.Frames(5400, seen);
        Log(seen);
        Assert.Empty(seen);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void ConvergesToTheSameScaleFromAboveAndBelow(int seed)
    {
        // From above: the full canvas is too slow; the scale steps down to 0.625 and stays.
        var above = new RenderScale(Settings);
        var model = new FrameTimeModel(above, 0, Pixels, seed: seed);
        model.Frames(3000);
        Assert.Equal(.625f, above.Scale);

        // From below: a heavier scene first holds the minimum, then the scene becomes the same as above; it climbs to 0.625.
        var below = new RenderScale(Settings);
        model = new FrameTimeModel(below, 0, 4 * Pixels, seed: seed);
        model.Frames(600);
        Assert.Equal(.5f, below.Scale);
        model.SceneMs = Pixels;
        var seen = new List<(int Frame, float Scale)>();
        model.Frames(3000, seen);
        Log(seen);
        Assert.Equal([.625f], seen.Select(c => c.Scale));
        Assert.True(model.Cost(below.Scale, 1) <= Settings.TargetFrameTime);
    }

    [Theory]
    [InlineData(1, .15)]
    [InlineData(2, .15)]
    [InlineData(3, .25)]
    [InlineData(4, .25)]
    public void DoesNotOscillate(int seed, double noise)
    {
        // Nine minutes at 30 fps with noisy frames, on the converged device and on one whose 0.875 sits just under the
        // threshold that steps down (4 + 44 * 0.766 = 37.7 ms against 38.3): the hysteresis allows at most one more step,
        // never back up and down again.
        foreach (var (fixedMs, sceneMs) in new[] { (0.0, Pixels), (4.0, 44.0) })
        {
            var scale = new RenderScale(Settings);
            var model = new FrameTimeModel(scale, fixedMs, sceneMs, seed: seed) { Noise = noise };
            model.Frames(600);
            var settled = scale.Scale;
            var seen = new List<(int Frame, float Scale)>();
            model.Frames(16000, seen);
            Log(seen);
            Assert.True(seen.Count <= 1, $"{seen.Count} changes after settling at {settled}");
            Assert.All(seen, c => Assert.True(c.Scale < settled));
        }
    }

    [Fact]
    public void RecoversAfterATransientSpike()
    {
        var scale = new RenderScale(Settings);
        var model = new FrameTimeModel(scale, 0, Pixels);
        model.Frames(600);
        Assert.Equal(.625f, scale.Scale);
        // Two seconds of 40 ms more per frame (a background tab, a thermal dip): the scale goes down while it lasts...
        model.ExtraMs = 40;
        var seen = new List<(int Frame, float Scale)>();
        model.Frames(60, seen);
        model.ExtraMs = 0;
        model.Frames(600, seen);
        Log(seen);
        Assert.Contains(seen, c => c.Scale == .5f);
        // ... and comes back to 0.625 within a few seconds, then stays.
        Assert.Equal(.625f, scale.Scale);
        Assert.True(seen[^1].Frame - seen[0].Frame < 300, $"recovered after {seen[^1].Frame - seen[0].Frame} frames");
        Assert.Equal(0, scale.BlockedMs);
    }

    [Fact]
    public void AUselessStepIsRetriedWithABoundedBackOff()
    {
        var scale = new RenderScale(Settings);
        // Bound by something other than pixels: 60 ms at any scale. Each try is undone; the tries come back after 4, 8, 16
        // and then every 32 seconds of frame time.
        var model = new FrameTimeModel(scale, 60, 0) { Noise = 0 };
        var seen = new List<(int Frame, float Scale)>();
        model.Frames(1700, seen);
        Log(seen);
        Assert.All(seen.Where(c => c.Scale != .875f), c => Assert.Equal(1f, c.Scale));
        var tries = seen.Where(c => c.Scale == .875f).Select(c => c.Frame).ToArray();
        Assert.Equal(6, tries.Length);
        // Each gap is the back-off (in 60 ms frames) plus the frames of the try (the ignored ones and the window).
        var expected = new[] { 4000.0, 8000, 16000, 32000, 32000 }.Select(ms => (int)Math.Ceiling(ms / 60) + RenderScale.Warmup + RenderScale.Settle).ToArray();
        // The first try also waits for the canvas to follow; this one cannot, so later tries do not ask again.
        expected[0] += RenderScale.Warmup;
        Assert.Equal(expected, tries.Zip(tries.Skip(1), (a, b) => b - a));
    }

    [Fact]
    public void AHeavierSceneLiftsTheBackOff()
    {
        var scale = new RenderScale(Settings);
        // 60 ms whatever the scale: tries are undone and the back-off grows to 32 s.
        var model = new FrameTimeModel(scale, 60, 0) { Noise = 0 };
        model.Frames(1200);
        Assert.Equal(1f, scale.Scale);
        Assert.True(scale.BlockedMs > 8000, $"blocked for {scale.BlockedMs} ms");
        // The scene becomes pixel-bound (20 + 110 * s²): frames 2x slower than when the step was undone lift the block, and
        // the scale steps down at once instead of waiting out the back-off.
        (model.FixedMs, model.SceneMs) = (20, 110);
        var seen = new List<(int Frame, float Scale)>();
        model.Frames(400, seen);
        Log(seen);
        Assert.True(seen[0].Frame - 1200 <= RenderScale.Warmup + RenderScale.Settle + 12, $"first step after {seen[0].Frame - 1200} frames");
        Assert.Equal(.5f, scale.Scale);
    }

    [Fact]
    public void StallsSpikesAndBackOffsAllocateNothing()
    {
        // The least of three runs (see CanvasScaleTests.CanvasChangesAllocateNothing).
        var least = long.MaxValue;
        for (var run = 0; run < 3; run++)
        {
            var scale = new RenderScale(Settings);
            var model = Phone(scale);
            (model.StallMs, model.StallFrame, model.VsyncMs) = (150, 5, 1000.0 / 60);
            model.Frames(300);
            var before = GC.GetAllocatedBytesForCurrentThread();
            model.Frames(2000);
            model.ExtraMs = 40;
            model.Frames(60);
            (model.ExtraMs, model.FixedMs, model.SceneMs) = (0, 60, 0);
            model.Frames(2000);
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.Equal(0, least);
    }
}
