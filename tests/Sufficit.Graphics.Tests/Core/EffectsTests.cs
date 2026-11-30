using Sufficit.Graphics.Effects;
using Sufficit.Graphics.Physics;

namespace Sufficit.Graphics.Tests;

public class EffectsTests
{
    [Fact]
    public void WindBlowsHorizontallyWithGustsAroundTheMean()
    {
        var wind = new Wind { Direction = new(3, 5, 4), Speed = 6, Gustiness = .4f };
        Assert.Equal(0, wind.Direction.Y);
        Assert.Equal(1, wind.Direction.Length(), 4);
        var samples = Enumerable.Range(0, 4000).Select(i => wind.GustFactor(new Vector3(i * .37f, 0, i * .11f), i * .05)).ToArray();
        Assert.Equal(1, samples.Average(), 1);
        Assert.InRange(samples.Max(), 1.25f, 1.4f);
        Assert.True(Vector3.Distance(Vector3.Normalize(wind.Velocity(Vector3.Zero, 1.3)), wind.Direction) < 1e-5f);
    }

    [Fact]
    public void WetnessAccumulatesInRainAndDriesAfterwards()
    {
        var weather = new Weather { Rain = 1 };
        for (var i = 0; i < 60; i++) weather.Advance(1);
        Assert.Equal(.5f, weather.Wetness, 2);
        weather.Rain = 0;
        weather.Advance(150);
        Assert.Equal(.25f, weather.Wetness, 2);
        Assert.Equal(210, weather.Time, 6);
    }

    [Fact]
    public void GerstnerWavesTravelAtDeepWaterSpeed()
    {
        var water = new WaterSurface();
        water.Waves.Clear();
        water.Waves.Add(new GerstnerWave(new Vector2(1, 0), 8, .2f, .5f));
        var speed = water.Waves[0].Omega / water.Waves[0].K; // √(g·L / 2π) ≈ 3.53 m/s
        Assert.Equal(MathF.Sqrt(9.8f * 8 / (2 * MathF.PI)), speed, 3);
        var later = water.Displacement(5, 0, 2);
        var earlier = water.Displacement(5 - speed * 2, 0, 0);
        Assert.True(Vector3.Distance(later, earlier) < 1e-3f);
        Assert.InRange(water.Height(0, 0, 0.7), -.2f, .2f);
        Assert.Equal(2, WaterSurface.Calm(Vector3.Zero, new(10, 10)).Waves.Count);
    }

    [Fact]
    public void DragFollowsTheQuadraticLaw()
    {
        var force = Aerodynamics.Drag(new Vector3(10, 0, 0), Vector3.Zero, 1, 1);
        Assert.Equal(61.25f, force.X, 2);
        Assert.Equal(Vector3.Zero, Aerodynamics.Drag(new Vector3(3, 0, 0), new Vector3(3, 0, 0), 1));
        // Wind towards +X pushes a pendulum swinging on X the same way a pivot accelerating towards -X would.
        Assert.True(Aerodynamics.PendulumWindAcceleration(new Vector3(8, 0, 0), Vector3.UnitX, .2, .05) < 0);
    }
}
