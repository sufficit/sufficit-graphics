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

    [Fact]
    public void AllocatesNothing()
    {
        var least = long.MaxValue;
        for (var run = 0; run < 3; run++)
        {
            var (_, model) = Device(.5, 7.3, 14.8, 1);
            model.Frames(300);
            var before = GC.GetAllocatedBytesForCurrentThread();
            model.Frames(4000);
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.Equal(0, least);
    }
}
