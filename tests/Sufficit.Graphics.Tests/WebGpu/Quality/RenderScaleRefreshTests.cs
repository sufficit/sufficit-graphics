using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

/// <summary>
/// Dynamic resolution holding the display's refresh (<see cref="DynamicResolution.HoldRefresh"/>): at 60 Hz the time between
/// frames never drops below 16.7 ms, so the scale must react to a few missed refreshes and find headroom by trying.
/// </summary>
public class RenderScaleRefreshTests
{
    private const double Refresh = 1000.0 / 60;

    private static (RenderScale Scale, FrameTimeModel Model) Device(double fixedMs, double sceneMs, double outputMs, int seed)
    {
        var scale = new RenderScale(new() { TargetFrameTime = Refresh, HoldRefresh = true, MinScale = .5f, Step = .0625f });
        return (scale, new FrameTimeModel(scale, fixedMs, sceneMs, outputMs, .32f, seed) { Noise = .05, VsyncMs = Refresh });
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void AFrameJustOverTheRefreshStepsDownAndStays(int seed)
    {
        // About a GTX 1050 Ti: 22.6 ms at the full canvas, 18 ms near 0.9, which the 15% tolerance would accept.
        var (scale, model) = Device(.5, 7.3, 14.8, seed);
        model.Frames(1200);
        var (held, changes) = (0, model.Changes);
        for (var i = 0; i < 18000; i++)
        {
            model.Frames(1);
            if (model.Cost(scale.Scale, model.Applied) < Refresh * 1.03) held++;
        }
        Assert.True(held > 16200, $"held in {held} of 18000 frames");
        Assert.True(model.Changes - changes <= 20, $"{model.Changes - changes} changes in five minutes");
        Assert.True(scale.Scale >= .75f, $"scale {scale.Scale}");
    }

    [Fact]
    public void ALighterSceneRaisesTheScaleAgain()
    {
        var (scale, model) = Device(1, 40, 10, 1);
        model.Frames(1200);
        Assert.True(scale.Scale < .7f, $"scale {scale.Scale}");
        model.SceneMs = 2;
        model.Frames(12000);
        Assert.Equal(1f, scale.Scale);
    }

    [Fact]
    public void AFrameWithinTheRefreshKeepsTheFullCanvas()
    {
        var (scale, model) = Device(1, 5, 7, 1);
        model.Frames(6000);
        Assert.Equal((1f, 0), (scale.Scale, model.Changes));
    }

    // A browser tab that presents every 17.8 ms, whatever is drawn, on a display configured as 60 Hz.
    private const double SlowTab = 17.8;

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void ATabSlowerThanTheTargetKeepsTheFullCanvas(double reading)
    {
        // 15 ms of GPU time fits the interval, but is over the share that counts as room to spare.
        var (scale, model) = Device(1, 6, 8, 1);
        (model.VsyncMs, model.GpuReading) = (SlowTab, reading);
        model.Frames(6000);
        Assert.Equal((1f, 0), (scale.Scale, model.Changes));
    }

    [Fact]
    public void ATabSlowerThanTheTargetRaisesTheScaleAgain()
    {
        var (scale, model) = Device(1, 40, 10, 1);
        model.VsyncMs = SlowTab;
        // Whole intervals of 17.8 ms hide some useful steps, so the descent takes longer than at 60 Hz.
        model.Frames(3000);
        Assert.True(scale.Scale < .7f, $"scale {scale.Scale}");
        model.SceneMs = 2;
        model.Frames(12000);
        Assert.Equal(1f, scale.Scale);
    }

    // The mean scale and the missed refreshes of five minutes, after the scale settled.
    private static (double Scale, int Missed) Run(double sceneMs, double outputMs, double hitches, double reading, int seed)
    {
        var (scale, model) = Device(.5, sceneMs, outputMs, seed);
        (model.HitchChance, model.GpuReading) = (hitches, reading);
        model.Frames(1200);
        var (sum, missed) = (0.0, model.Missed);
        for (var i = 0; i < 18000; i++)
        {
            model.Frames(1);
            sum += scale.Scale;
        }
        return (sum / 18000, model.Missed - missed);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void ProcessorHitchesKeepTheScaleWhenTheGpuHasRoom(int seed)
    {
        // 9.5 ms of GPU time at the full canvas; one frame in seventeen waits for the processor.
        var pace = Run(5, 4, .06, 0, seed);
        var gated = Run(5, 4, .06, 1, seed);
        Assert.True(pace.Scale < .8, $"without GPU timing {pace.Scale}");
        Assert.True(gated.Scale > .97, $"with GPU timing {gated.Scale}");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void ABusyProcessorRightAfterAChangeKeepsTheScale(int seed)
    {
        // The first burst starts with the measurements empty, as after every change of the scale.
        var (scale, model) = Device(.5, 5, 4, seed);
        (model.BurstFrames, model.GpuReading) = (45, 1);
        model.Frames(18000);
        Assert.Equal((1f, 0), (scale.Scale, model.Changes));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(.6, 1)]
    [InlineData(1, 2)]
    [InlineData(.6, 2)]
    public void ABusyGpuStillStepsDown(double reading, int seed)
    {
        // Timestamps that show only part of the cost must not hide a GPU at its limit.
        var pace = Run(7.3, 14.8, 0, 0, seed);
        var gated = Run(7.3, 14.8, 0, reading, seed);
        Assert.True(gated.Missed <= pace.Missed + 90, $"missed {gated.Missed} against {pace.Missed}");
    }

    [Fact]
    public void AllocatesNothing()
    {
        var least = long.MaxValue;
        for (var run = 0; run < 3; run++)
        {
            var (_, model) = Device(.5, 7.3, 14.8, 1);
            model.GpuReading = 1;
            model.Frames(300);
            var before = GC.GetAllocatedBytesForCurrentThread();
            model.Frames(4000);
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.Equal(0, least);
    }
}
