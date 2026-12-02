using Sufficit.Graphics.Viewer;

namespace Sufficit.Graphics.Tests;

/// <summary>The bar's controls a rendering worker (worker=1) sends to the page (<see cref="WorkerControls"/>).</summary>
public sealed class WorkerControlsTests
{
    [Fact]
    public void ControlsRoundTripThroughJson()
    {
        var controls = new WorkerControls(false, "drunk", ["walk", "clip 1"], 1, true, "0.5", ["red", "\"blue\""], 0);
        var read = WorkerControls.Parse(controls.Write());
        Assert.Equal((controls.Balance, controls.Profile, controls.Clip, controls.Paused, controls.Speed, controls.Variant),
            (read.Balance, read.Profile, read.Clip, read.Paused, read.Speed, read.Variant));
        Assert.Equal(controls.Clips, read.Clips);
        Assert.Equal(controls.Variants, read.Variants);
    }

    [Fact]
    public void TheBalanceDemoShowsItsProfile()
    {
        var session = new ViewerSession();
        session.ShowDemo();
        session.ProfileName = "fatigued";
        var controls = WorkerControls.Parse(WorkerControls.Of(session).Write());
        Assert.True(controls.Balance);
        Assert.Equal("fatigued", controls.Profile);
        Assert.Equal("1", controls.Speed);
        Assert.Empty(controls.Clips);
    }

    [Fact]
    public void AModelShowsItsClipsAndVariants()
    {
        var session = new ViewerSession();
        var empty = WorkerControls.Of(session);
        Assert.False(empty.Balance);
        Assert.Empty(empty.Variants);
        Assert.Equal(-1, empty.Variant);
        session.Player.Speed = .25f;
        session.Player.Paused = true;
        var controls = WorkerControls.Of(session);
        Assert.Equal("0.25", controls.Speed);
        Assert.True(controls.Paused);
    }
}
