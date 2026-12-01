using System.Numerics;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

/// <summary>C27: sun, moon and star-field positions from time, latitude and day (north -Z, east +X, +Y up).</summary>
public class CelestialPositionsTests
{
    private static float Elevation(Vector3 d) => MathF.Asin(d.Y) * 180 / MathF.PI;

    [Fact]
    public void TheEquinoxSunCrossesTheZenithAtTheEquator()
    {
        var noon = CelestialPositions.Sun(12, 0, 80, 0);
        Assert.Equal(90, Elevation(noon), 0);
        // Rises in the east, sets in the west, and is below the horizon at midnight.
        var morning = CelestialPositions.Sun(6, 0, 80, 0);
        Assert.InRange(Elevation(morning), -1, 1);
        Assert.True(morning.X > .99f, $"{morning}");
        Assert.True(CelestialPositions.Sun(18, 0, 80, 0).X < -.99f);
        Assert.Equal(-90, Elevation(CelestialPositions.Sun(0, 0, 80, 0)), 0);
    }

    [Fact]
    public void TheSolsticeNoonSunStandsAtNinetyMinusLatitudePlusTilt()
    {
        var june = CelestialPositions.Sun(12, 40, 172, 0);
        Assert.Equal(90 - 40 + 23.44f, Elevation(june), 0);
        // North of the tropics the noon sun is in the south (+Z).
        Assert.True(june.Z > 0 && MathF.Abs(june.X) < 1e-3f, $"{june}");
        Assert.Equal(90 - 40 - 23.44f, Elevation(CelestialPositions.Sun(12, 40, 355, 0)), 0);
        // In the southern hemisphere it culminates in the north.
        Assert.True(CelestialPositions.Sun(12, -30, 172, 0).Z < 0);
    }

    [Fact]
    public void TheNorthAngleTurnsTheCompass()
    {
        var turned = CelestialPositions.Sun(6, 0, 80, MathF.PI / 2);
        var expected = Vector3.Transform(CelestialPositions.Sun(6, 0, 80, 0), Matrix4x4.CreateRotationY(MathF.PI / 2));
        Assert.True(Vector3.Distance(turned, expected) < 1e-4f, $"{turned} against {expected}");
    }

    [Fact]
    public void TheFullMoonIsOppositeTheSunAndTheNewMoonWithIt()
    {
        var sun = CelestialPositions.Sun(21, 35, 80, 0);
        Assert.True(Vector3.Dot(sun, CelestialPositions.Moon(21, 35, 80, .5f, 0)) < -.99f);
        Assert.True(Vector3.Dot(sun, CelestialPositions.Moon(21, 35, 80, 0, 0)) > .99f);
        // First quarter: 90 degrees east of the sun along the ecliptic.
        Assert.Equal(0, Vector3.Dot(sun, CelestialPositions.Moon(21, 35, 80, .25f, 0)), 1);
        // The preset night has the full moon up.
        Assert.True(Sky.Night().MoonDirectionNow().Y > .3f);
    }

    [Fact]
    public void ThePoleStandsAtTheLatitudeAboveTheNorthHorizon()
    {
        var pole = CelestialPositions.Pole(40, 0);
        Assert.Equal(40, Elevation(pole), 1);
        Assert.True(pole.Z < 0);
        // The sun turns about the pole: its angle to the pole (90 degrees minus the declination) is fixed through the day.
        var angles = Enumerable.Range(0, 24).Select(h => Vector3.Dot(CelestialPositions.Sun(h, 40, 172, 0), pole)).ToArray();
        Assert.True(angles.Max() - angles.Min() < 1e-4f);
        // A sidereal day is a full turn: the angle grows by 2π over 24 hours plus the sun's daily step.
        var a = CelestialPositions.SiderealAngle(3, 100);
        var b = CelestialPositions.SiderealAngle(4, 100);
        Assert.Equal(MathF.PI / 12, (b - a + 2 * MathF.PI) % (2 * MathF.PI), 3);
    }

    [Fact]
    public void PresetsGiveTheirTimesOfDay()
    {
        Assert.InRange(Elevation(Sky.Noon().SunDirectionNow()), 70, 75);
        Assert.InRange(Elevation(Sky.Morning().SunDirectionNow()), 20, 45);
        Assert.InRange(Elevation(Sky.Sunset().SunDirectionNow()), 1, 6);
        Assert.InRange(Elevation(Sky.Dusk().SunDirectionNow()), -8, -2);
        Assert.True(Elevation(Sky.Night().SunDirectionNow()) < -12);
        Assert.True(Sky.Sunset().SunDirectionNow().X < 0, "sets in the west");
        Assert.Null(Sky.Preset("unknown"));
        Assert.NotNull(Sky.Preset("Sunset"));
        Assert.Equal(new Vector3(0, 1, 0), new Sky { SunDirection = new(0, 5, 0) }.SunDirectionNow());
    }
}
