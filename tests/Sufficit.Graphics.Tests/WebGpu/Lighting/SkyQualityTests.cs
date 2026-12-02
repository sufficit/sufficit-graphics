using System.Numerics;
using Sufficit.Graphics.WebGpu;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

/// <summary>
/// C33: the procedural sky's quality levels (<see cref="SkyQuality"/>): decided per device class, the sizes they stand for,
/// the environment and upload they give, and pooled maps, so a moving sun allocates nothing once the pool is full.
/// </summary>
public class SkyQualityTests(ITestOutputHelper output)
{
    [Fact]
    public void TheDesktopKeepsTheSkyOfC27AndMobileGpusUseMedium()
    {
        var desktop = RenderQualityDecision.Decide(new WebGpuViewOptions(), "NVIDIA GeForce RTX 4070", null);
        var mobile = RenderQualityDecision.Decide(new WebGpuViewOptions(), "arm bifrost Mali-G72", null);
        Assert.Equal(SkyQuality.High, desktop.SkyQuality);
        Assert.Equal(SkyQuality.Medium, mobile.SkyQuality);
        Assert.DoesNotContain("sky", desktop.Summary);
        Assert.EndsWith(", sky medium", mobile.Summary);
        // Overrides per class, and the desktop options everywhere without a mobile profile.
        var options = new WebGpuViewOptions { SkyQuality = SkyQuality.Low, Mobile = new MobileQuality { SkyQuality = SkyQuality.High } };
        Assert.Equal(SkyQuality.Low, RenderQualityDecision.Decide(options, "NVIDIA", null).SkyQuality);
        Assert.Equal(SkyQuality.High, RenderQualityDecision.Decide(options, "arm bifrost", null).SkyQuality);
        Assert.Equal(SkyQuality.Low, RenderQualityDecision.Decide(new WebGpuViewOptions { SkyQuality = SkyQuality.Low, Mobile = null }, "arm bifrost", null).SkyQuality);
    }

    [Fact]
    public void EachLevelStandsForSmallerTablesMapsAndPrefilters()
    {
        // High is C27 exactly: 48 x 24 cells of 16 steps, a 256 x 128 map, a 128 cube, five mips, 96 samples.
        Assert.Equal(new SkyDetail(48, 24, 16, 256, 128, 5, 96), SkyDetail.Of(SkyQuality.High));
        Assert.Equal((SkyEnvironment.Width, SkyEnvironment.CubeSize), (SkyDetail.High.MapWidth, SkyDetail.High.CubeSize));
        var (medium, low) = (SkyDetail.Of(SkyQuality.Medium), SkyDetail.Of(SkyQuality.Low));
        Assert.Equal(new SkyDetail(40, 16, 8, 256, 64, 4, 16), medium);
        Assert.Equal(new SkyDetail(40, 12, 6, 128, 32, 3, 12), low);
        // Ray-march work per table and the prefilter's roughest mip stays 8 x 8 texels.
        static int Work(SkyDetail d) => d.TableRows * d.TableColumns * d.Steps;
        Assert.True(Work(medium) * 3 < Work(SkyDetail.High) && Work(low) < Work(medium));
        foreach (var d in new[] { SkyDetail.High, medium, low }) Assert.Equal(8, d.CubeSize >> (d.SpecularLevels - 1));
    }

    [Theory]
    [InlineData(SkyQuality.Medium)]
    [InlineData(SkyQuality.Low)]
    public void LowerLevelsGiveSmallerUploadsWithNearlyTheSameIrradiance(SkyQuality quality)
    {
        var detail = SkyDetail.Of(quality);
        foreach (var sky in new[] { Sky.Noon(), Sky.Sunset(), Sky.Night() })
        {
            var (high, lower) = (new SkyState(), new SkyState());
            high.Advance(sky, 0, exact: true);
            lower.Advance(sky, 0, exact: true, quality);
            var map = lower.Environment!;
            Assert.Equal((detail.MapWidth, detail.MapHeight, detail.CubeSize), (map.Width, map.Height, map.CubeSize));
            var upload = EnvironmentUpload.Prepare(map);
            Assert.Equal((detail.CubeSize * 2, detail.CubeSize, detail.SpecularLevels, detail.PrefilterSamples),
                (upload.BaseSize, upload.SpecularSize, upload.Roughness.Length, upload.Samples));
            Assert.Equal(1, upload.Roughness[^1]);
            // The diffuse light (SH9) of the coarser sky is within a few percent of High's, up and sideways.
            var reference = EnvironmentUpload.Prepare(high.Environment!).Irradiance;
            foreach (var n in new[] { Vector3.UnitY, Vector3.UnitX, -Vector3.UnitZ })
            {
                var (a, b) = (Sufficit.Graphics.Assets.EnvironmentMap.EvaluateSH9(reference, n), Sufficit.Graphics.Assets.EnvironmentMap.EvaluateSH9(upload.Irradiance, n));
                var error = Vector3.Distance(a, b) / a.Length();
                output.WriteLine($"{quality} {sky.TimeOfDay} h, normal {n}: irradiance {a} against {b} ({error:P1})");
                Assert.True(error < .06f, $"{quality} at {sky.TimeOfDay} h: {error:P1}");
            }
        }
    }

    [Fact]
    public void MapsArePooledAndTheirUploadsFollowTheTexels()
    {
        var sky = new Sky { TimeOfDay = 8, GenerationBudget = 0, EnvironmentUpdateInterval = 0 };
        var state = new SkyState();
        var maps = new List<Sufficit.Graphics.Assets.EnvironmentMap>();
        for (var i = 0; i < 2 * SkyEnvironment.PoolSize; i++)
        {
            sky.TimeOfDay += .2f;
            state.Advance(sky, 1, exact: false, SkyQuality.Medium);
            maps.Add(state.Environment!);
        }
        // Consecutive maps differ (the renderers compare by reference); the pool comes round every PoolSize generations.
        for (var i = 1; i < maps.Count; i++) Assert.NotSame(maps[i - 1], maps[i]);
        Assert.Same(maps[0], maps[SkyEnvironment.PoolSize]);
        // The remembered upload of a reused map carries its new texels and SH9, as Prepare computes them from scratch.
        var map = maps[^1];
        var remembered = EnvironmentUpload.Prepare(map);
        var fresh = EnvironmentUpload.Prepare(new Sufficit.Graphics.Assets.EnvironmentMap(map.Width, map.Height, (float[])map.Rgb.Clone()) { CubeSize = map.CubeSize });
        Assert.Equal(fresh.Equirect, remembered.Equirect);
        for (var k = 0; k < 9; k++) Assert.True(Vector3.Distance(fresh.Irradiance[k], remembered.Irradiance[k]) < 1e-5f, $"SH {k}");
    }

    [Fact]
    public void ChangingTheLevelGeneratesAgainAtOnce()
    {
        var sky = Sky.Noon();
        var state = new SkyState();
        state.Advance(sky, 1 / 60.0, exact: false);
        Assert.Equal(SkyEnvironment.CubeSize, state.Environment!.CubeSize);
        state.Advance(sky, 1 / 60.0, exact: false, SkyQuality.Medium);
        Assert.Equal((2, 64), (state.Generations, state.Environment!.CubeSize));
        state.Advance(sky, 1 / 60.0, exact: false, SkyQuality.Medium);
        Assert.Equal(2, state.Generations);
    }

    [Fact]
    public void AMediumGenerationSpreadOverFramesTakesFewerUnits()
    {
        var sky = new Sky { TimeOfDay = 10, EnvironmentUpdateInterval = 0, GenerationBudget = 1e-6f };
        var state = new SkyState();
        state.Advance(sky, 0, exact: false, SkyQuality.Medium);
        sky.TimeOfDay += .5f;
        var frames = 0;
        while (state.Generations == 1 && frames < 5000)
        {
            state.Advance(sky, 1 / 60.0, exact: false, SkyQuality.Medium);
            frames++;
        }
        var medium = SkyDetail.Of(SkyQuality.Medium);
        Assert.Equal(medium.TableRows * medium.TableColumns + medium.MapHeight / 2 * (2 * medium.MapWidth / SkyEnvironment.RunTexels + medium.MapWidth / 2 / SkyEnvironment.RunTexels), frames);
    }

    [Theory]
    [InlineData(SkyQuality.High)]
    [InlineData(SkyQuality.Medium)]
    public void AMovingSunAllocatesNothingOnceThePoolIsFull(SkyQuality quality)
    {
        // A time-lapse: a generation every few frames, spread over frames, as the viewer's daycycle runs it.
        var sky = new Sky { TimeOfDay = 9, EnvironmentUpdateInterval = 0, GenerationBudget = .2f };
        var lighting = new SceneLighting { Sky = sky };
        void Run(int frames)
        {
            for (var i = 0; i < frames; i++)
            {
                sky.TimeOfDay += .01f; // 0.15 degrees a frame
                lighting.AdvanceSky(1 / 60.0, exact: false, quality);
            }
        }
        Run(400);
        var before = lighting.SkyEnvironments;
        var least = long.MaxValue;
        // The budget is wall-clock time: a slow or busy machine (the coverage job) makes fewer maps per frame, so the rounds
        // go on until three maps were made (at most 30 rounds of 200 frames) instead of counting on a fixed number of frames.
        var rounds = 0;
        for (; rounds < 30 && (rounds < 3 || lighting.SkyEnvironments - before < 3); rounds++)
        {
            var bytes = GC.GetAllocatedBytesForCurrentThread();
            Run(200);
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - bytes);
        }
        output.WriteLine($"{quality}: {lighting.SkyEnvironments - before} environments in {rounds * 200} frames; {least} bytes in the best run of 200");
        Assert.True(lighting.SkyEnvironments - before >= 3, "the sun moved past the update angle");
        Assert.Equal(0, least);
    }
}
