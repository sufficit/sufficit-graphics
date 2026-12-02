using System.Numerics;
using Sufficit.Graphics.WebGpu;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

/// <summary>
/// C27: the procedural sky's colour model (atmosphere, key light, exposure adaptation) and its environment generation
/// (throttle, cube size, allocations). Positions are in <see cref="CelestialPositionsTests"/>.
/// </summary>
public class SkyTests(ITestOutputHelper output)
{
    private const float R0 = SkyAtmosphere.BottomRadius + SkyAtmosphere.ViewerAltitude;
    private static readonly Vector3 Luminance = new(.2126f, .7152f, .0722f);

    [Fact]
    public void SunlightThroughTheAtmosphereReddensTowardsTheHorizon()
    {
        var atmosphere = SkyAtmosphere.For(1, new Vector3(.3f));
        var zenith = atmosphere.ToLight(R0, 1);
        var low = atmosphere.ToLight(R0, MathF.Sin(4 * MathF.PI / 180));
        output.WriteLine($"transmittance zenith {zenith}, 4 degrees {low}");
        // Blue scatters most: red > green > blue, overhead about 0.9 for red.
        Assert.True(zenith.X > zenith.Y && zenith.Y > zenith.Z, $"{zenith}");
        Assert.InRange(zenith.X, .85f, .98f);
        Assert.InRange(zenith.Z, .6f, .85f);
        Assert.True(low.X > 3 * low.Z && low.X < zenith.X, $"{low}");
        // Below the horizon the planet shadows the light; just above it some still passes.
        Assert.Equal(Vector3.Zero, atmosphere.ToLight(R0, MathF.Sin(-2 * MathF.PI / 180)));
        Assert.True(atmosphere.ToLight(R0, MathF.Sin(.5f * MathF.PI / 180)).X > 0);
        // Haze dims the sun.
        Assert.True(SkyAtmosphere.For(4, new Vector3(.3f)).ToLight(R0, 1).X < zenith.X);
    }

    [Fact]
    public void TheNoonSkyIsBlueAndTheSunsetHorizonWarm()
    {
        var atmosphere = SkyAtmosphere.For(1, new Vector3(.3f));
        var view = new SkyView();
        var noon = Vector3.Normalize(new Vector3(0, 3, 1));
        view.Compute(atmosphere, noon.Y);
        var zenith = view.Radiance(Vector3.UnitY, noon);
        var horizon = view.Radiance(Vector3.Normalize(new Vector3(1, .05f, 0)), noon);
        output.WriteLine($"noon: zenith {zenith}, horizon {horizon}");
        Assert.True(zenith.Z > zenith.Y && zenith.Y > zenith.X, $"zenith {zenith}");
        // The horizon is brighter and whiter than the zenith (longer path, multiple scattering).
        Assert.True(Vector3.Dot(horizon, Luminance) > Vector3.Dot(zenith, Luminance));
        Assert.True(horizon.X / horizon.Z > zenith.X / zenith.Z);

        var sunset = Vector3.Normalize(new Vector3(-1, .03f, 0));
        view.Compute(atmosphere, sunset.Y);
        var towards = view.Radiance(Vector3.Normalize(new Vector3(-1, .04f, .15f)), sunset);
        var away = view.Radiance(Vector3.Normalize(new Vector3(1, .04f, 0)), sunset);
        var up = view.Radiance(Vector3.UnitY, sunset);
        output.WriteLine($"sunset: towards the sun {towards}, away {away}, zenith {up}");
        Assert.True(towards.X > towards.Z, $"towards {towards}");
        Assert.True(Vector3.Dot(towards, Luminance) > 2 * Vector3.Dot(away, Luminance));
        Assert.True(up.Z > up.X, $"zenith at sunset {up}");
    }

    [Fact]
    public void TheSkyLightsTheGroundLessThanTheSunAtNoon()
    {
        var atmosphere = SkyAtmosphere.For(1, new Vector3(.3f));
        var sky = Vector3.Dot(atmosphere.SkyIrradiance(.94f), Luminance);
        var sun = Vector3.Dot(atmosphere.ToLight(R0, .94f), Luminance) * .94f;
        output.WriteLine($"ground illuminance per unit sun: sky {sky:0.000}, sun {sun:0.000}");
        // A clear sky gives roughly 10% to 25% of the global illuminance.
        Assert.InRange(sky / (sky + sun), .08f, .3f);
        // Twilight: the sun is down, the sky still lights the ground, and it fades with depth.
        var twilight = Vector3.Dot(atmosphere.SkyIrradiance(-.05f), Luminance);
        Assert.InRange(twilight, 1e-5f, sky * .1f);
        Assert.True(Vector3.Dot(atmosphere.SkyIrradiance(-.2f), Luminance) < twilight);
    }

    [Fact]
    public void TheKeyLightIsTheSunByDayAndTheMoonAtNight()
    {
        var state = new SkyState();
        var noon = Sky.Noon();
        state.Advance(noon, 0, exact: true);
        output.WriteLine($"noon: key {state.KeyRadiance} from {state.KeyDirection}, exposure x{state.ExposureScale:0.00}");
        Assert.Equal(-noon.SunDirectionNow(), state.KeyDirection);
        Assert.InRange(state.KeyRadiance.X, 2, 2.6f);
        Assert.Equal(1, state.ExposureScale);

        state.Advance(Sky.Sunset(), 0, exact: true);
        var sunset = state.KeyRadiance;
        output.WriteLine($"sunset: key {sunset}, sun elevation {MathF.Asin(state.Sun.Y) * 180 / MathF.PI:0.0} degrees, exposure x{state.ExposureScale:0.00}");
        Assert.True(sunset.X > 1.5f * sunset.Y && sunset.Y > sunset.Z, $"{sunset}");
        Assert.InRange(state.ExposureScale, 1.5f, 8);

        var night = Sky.Night();
        state.Advance(night, 0, exact: true);
        output.WriteLine($"night: key {state.KeyRadiance} from {state.KeyDirection}, exposure x{state.ExposureScale:0.00}");
        Assert.Equal(1, state.Night);
        Assert.Equal(-night.MoonDirectionNow(), state.KeyDirection);
        Assert.True(state.KeyRadiance.Z > state.KeyRadiance.X && state.KeyRadiance.X > 0, $"{state.KeyRadiance}");
        Assert.InRange(state.ExposureScale, 5, 16);
        // A moonless night is darker still, up to the cap.
        state.Advance(new Sky { TimeOfDay = 23, MoonPhase = 0 }, 0, exact: true);
        Assert.Equal(16, state.ExposureScale);
    }

    [Fact]
    public void TheMoonFollowsTheLambertSpherePhaseLaw()
    {
        var state = new SkyState();
        float At(float phase)
        {
            var sky = new Sky { TimeOfDay = 22, DayOfYear = 80, Latitude = 0, MoonPhase = phase };
            state.Advance(sky, 0, exact: true);
            return state.MoonIlluminance(sky) / sky.MoonIlluminance;
        }
        Assert.Equal(1, At(.5f), 3);
        Assert.Equal(0, At(0), 3);
        Assert.Equal(1 / MathF.PI, At(.25f), 2);
    }

    [Fact]
    public void TheEnvironmentIsGeneratedAgainOnlyWhenTheSunMovedAndTheThrottleAllows()
    {
        var sky = new Sky { TimeOfDay = 10, EnvironmentUpdateAngle = 1, EnvironmentUpdateInterval = .5f, GenerationBudget = 0 };
        var state = new SkyState();
        state.Advance(sky, 0, exact: false);
        var first = state.Environment;
        Assert.NotNull(first);
        Assert.Equal(SkyEnvironment.CubeSize, first!.CubeSize);
        Assert.Equal(1, state.Generations);
        // The sun turns 15 degrees an hour: 0.02 h is 0.3 degrees, under the update angle.
        sky.TimeOfDay += .02f;
        state.Advance(sky, 1, exact: false);
        Assert.Same(first, state.Environment);
        // 0.1 h more is past the angle, and a second has passed: generated again.
        sky.TimeOfDay += .1f;
        state.Advance(sky, 1, exact: false);
        Assert.Equal(2, state.Generations);
        // Past the angle again, but within the interval: held until the interval has passed.
        sky.TimeOfDay += .1f;
        state.Advance(sky, .1, exact: false);
        Assert.Equal(2, state.Generations);
        state.Advance(sky, .5, exact: false);
        Assert.Equal(3, state.Generations);
        // Exact frames ignore the interval; a changed setting of the atmosphere also generates.
        sky.TimeOfDay += .1f;
        state.Advance(sky, 0, exact: true);
        Assert.Equal(4, state.Generations);
        sky.Haze = 2;
        state.Advance(sky, 0, exact: true);
        Assert.Equal(5, state.Generations);
        state.Advance(sky, 10, exact: false);
        Assert.Equal(5, state.Generations);
    }

    [Fact]
    public void AGenerationIsSpreadOverFramesWithinTheBudget()
    {
        // A budget this small runs one unit per frame: a table cell (one ray march) or a run of map texels.
        var sky = new Sky { TimeOfDay = 10, EnvironmentUpdateInterval = 0, GenerationBudget = 1e-6f };
        var state = new SkyState();
        state.Advance(sky, 0, exact: false);
        var first = state.Environment;
        Assert.Equal(1, state.Generations); // the first map is made at once
        sky.TimeOfDay += .5f;
        var frames = 0;
        while (state.Generations == 1 && frames < 5000)
        {
            state.Advance(sky, 1 / 60.0, exact: false);
            frames++;
            if (state.Generations == 1) Assert.Same(first, state.Environment); // the previous map stays meanwhile
        }
        output.WriteLine($"{frames} frames for one generation");
        // By day: every cell of the sun's table, then the 128 map rows in runs of 32 texels, and after every second row the
        // runs of a row of the SH9 projection (C33: a whole row overran the budget on interpreted WebAssembly).
        Assert.Equal(SkyDetail.High.TableRows * SkyDetail.High.TableColumns + 64 * (2 * 256 / 32 + 128 / 32), frames);
        Assert.NotSame(first, state.Environment);
        // An exact frame finishes a generation under way, then makes the current one.
        sky.TimeOfDay += .5f;
        state.Advance(sky, 1 / 60.0, exact: false);
        sky.TimeOfDay += .5f;
        state.Advance(sky, 0, exact: true);
        Assert.Equal(4, state.Generations);
        Assert.False(state.Advancing);
    }

    [Fact]
    public void TheSkyMapIsSkyAboveAndGroundBelowTheHorizon()
    {
        var state = new SkyState();
        state.Advance(Sky.Noon(), 0, exact: true);
        var map = state.Environment!;
        var up = map.Sample(Vector3.UnitY);
        var down = map.Sample(-Vector3.UnitY);
        output.WriteLine($"noon map: zenith {up}, nadir {down}");
        Assert.True(up.Z > up.X);
        // The ground is the albedo (warm grey) lit by sun and sky: brighter than the zenith sky at noon.
        Assert.True(down.X > down.Z && Vector3.Dot(down, Luminance) > Vector3.Dot(up, Luminance), $"{down}");
        var upload = EnvironmentUpload.Prepare(map);
        Assert.Equal((256, 128, 5), (upload.BaseSize, upload.SpecularSize, upload.Roughness.Length));
        // Maps without a cube size keep the default cube.
        var neutral = EnvironmentUpload.Prepare(Sufficit.Graphics.Assets.EnvironmentMap.Neutral(64, 32));
        Assert.Equal((EnvironmentUpload.BaseCubeSize, EnvironmentUpload.SpecularCubeSize), (neutral.BaseSize, neutral.SpecularSize));
    }

    [Fact]
    public void TheUploadPreparedDuringGenerationMatchesPrepare()
    {
        // The generator writes the half floats and the SH9 row by row, so the upload costs nothing when the map is done.
        var state = new SkyState();
        state.Advance(Sky.Sunset(), 0, exact: true);
        var map = state.Environment!;
        var remembered = EnvironmentUpload.Prepare(map);
        Assert.Same(remembered, EnvironmentUpload.Prepare(map));
        var fresh = EnvironmentUpload.Prepare(new Sufficit.Graphics.Assets.EnvironmentMap(map.Width, map.Height, map.Rgb) { CubeSize = map.CubeSize });
        Assert.Equal(fresh.Equirect, remembered.Equirect);
        Assert.Equal((fresh.Width, fresh.Height, fresh.BaseSize, fresh.SpecularSize), (remembered.Width, remembered.Height, remembered.BaseSize, remembered.SpecularSize));
        for (var k = 0; k < 9; k++) Assert.True(Vector3.Distance(fresh.Irradiance[k], remembered.Irradiance[k]) < 1e-5f, $"SH {k}");
    }

    [Fact]
    public void SteadyAndSlowSkyFramesAllocateNothing()
    {
        var sky = new Sky { TimeOfDay = 9, EnvironmentUpdateAngle = 5 };
        var lighting = new SceneLighting { Sky = sky };
        for (var i = 0; i < 3; i++) lighting.AdvanceSky(1 / 60.0, exact: false);
        var least = long.MaxValue;
        for (var round = 0; round < 3; round++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 100; i++)
            {
                sky.TimeOfDay += .0005f; // 0.0075 degrees a frame: below the update angle for the whole run
                lighting.AdvanceSky(1 / 60.0, exact: false);
            }
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        output.WriteLine($"300 sky frames: {least} bytes in the best run of 100");
        Assert.Equal(0, least);
    }
}
