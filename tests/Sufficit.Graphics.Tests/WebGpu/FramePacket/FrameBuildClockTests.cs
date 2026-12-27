using System.Diagnostics;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

/// <summary>The C# time of a packet build, split by stage (<see cref="WebGpuStats.Build"/>).</summary>
public class FrameBuildClockTests
{
    private static long Ms(double ms) => (long)(ms * Stopwatch.Frequency / 1000);

    [Fact]
    public void AStageMarkedTwiceAddsUpAndTheRestStaysApart()
    {
        var clock = new FrameBuildClock();
        clock.Start(Ms(100));
        clock.Mark(FrameStage.Lights, Ms(101));
        clock.Mark(FrameStage.Culling, Ms(105));
        clock.Mark(FrameStage.Lights, Ms(107));
        clock.Finish();
        // The first frame weighs a tenth.
        Assert.Equal(.3, clock.Timings.Lights, 2);
        Assert.Equal(.4, clock.Timings.Culling, 2);
        Assert.Equal(0, clock.Timings.Shadows);
        Assert.Equal(.7, clock.Timings.Total, 2);
    }

    [Fact]
    public void UpdatingTheWorldIsApartFromLookingForSceneChanges()
    {
        var clock = new FrameBuildClock();
        clock.Start(Ms(100));
        clock.Mark(FrameStage.Scene, Ms(102));
        clock.Mark(FrameStage.World, Ms(105));
        clock.Finish();
        Assert.Equal(.2, clock.Timings.Scene, 2);
        Assert.Equal(.3, clock.Timings.World, 2);
        Assert.Equal(.5, clock.Timings.Total, 2);
    }

    [Fact]
    public void TimeBetweenFramesBelongsToNoStage()
    {
        var clock = new FrameBuildClock();
        for (var frame = 0; frame < 200; frame++)
        {
            clock.Start(Ms(frame * 16));
            clock.Mark(FrameStage.Packet, Ms(frame * 16 + 2));
            clock.Finish();
        }
        Assert.Equal(2, clock.Timings.Total, 2);
    }

    [Fact]
    public void ABuiltPacketReportsItsStages()
    {
        var scene = TestScenes.Forest(200);
        var builder = new FrameBuilder(scene, new GpuResources(scene, scene.Water));
        Assert.Equal(default, builder.BuildTimings);
        builder.BuildPacket(new OrbitCamera { Target = new(0, 1, 0), Radius = 25, Beta = 1.2f, Far = 500 }, 1.5f, new SceneLighting { Environment = null });
        var build = builder.BuildTimings;
        Assert.True(build.Total > 0);
        Assert.All(new[] { build.Scene, build.Collect, build.Objects, build.Culling, build.Shadows, build.Lights, build.Packet, build.World }, ms => Assert.True(ms >= 0));
    }
}
