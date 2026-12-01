using System.Numerics;
using Sufficit.Graphics.Viewer;
using Sufficit.Graphics.WebGpu;
using Sufficit.Graphics.WebGpu.Native;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

/// <summary>
/// C27 on the GPU: the procedural sky at noon, sunset and night (background, discs, stars, image-based lighting from the
/// generated map, the key light), a sun that moves regenerating the environment, and a sky switched off restoring the
/// previous lighting exactly.
/// </summary>
[Trait(TestCategory.Name, TestCategory.Gpu)]
[Collection(GpuCollection.Name)]
public class NativeSkyTests(ITestOutputHelper output)
{
    private const int Width = 192, Height = 128;

    // A few trees on the ground, seen level from the side the sky preset faces (azimuth in degrees around +Y from +Z).
    private static void Aim(NativeRenderer renderer, float azimuth, float elevation = 4, float fov = 70)
    {
        var camera = renderer.Camera;
        (camera.Target, camera.Radius, camera.FieldOfView) = (new Vector3(0, 3, 0), 30, fov * MathF.PI / 180);
        (camera.Alpha, camera.Beta, camera.Near, camera.Far) = (MathF.PI / 2 - azimuth * MathF.PI / 180, MathF.PI / 2 - elevation * MathF.PI / 180, .3f, 3000);
    }

    // Mean colour of a band of rows (0 is the top).
    private static Vector3 Band(RenderedImage image, int from, int to)
    {
        var sum = Vector3.Zero;
        for (var y = from; y < to; y++)
            for (var x = 0; x < image.Width; x++)
            {
                var i = (y * image.Width + x) * 4;
                sum += new Vector3(image.Rgba[i], image.Rgba[i + 1], image.Rgba[i + 2]);
            }
        return sum / ((to - from) * image.Width);
    }

    private static RenderedImage Draw(NativeRenderer renderer, Sky sky, float azimuth, float elevation = 4, float fov = 70)
    {
        renderer.Lighting.Sky = sky;
        Aim(renderer, azimuth, elevation, fov);
        return renderer.Render(Width, Height);
    }

    [SkippableFact]
    public void NoonSunsetAndNightLookTheirPart()
    {
        using var renderer = NativeGpu.Create(output);
        renderer.Load(ForestDemo.Create(16), frameCamera: false);
        // Noon, looking north (away from the sun): a blue sky above a paler horizon.
        var noon = Draw(renderer, Sky.Noon(), 180);
        var (noonTop, noonHorizon) = (Band(noon, 0, 12), Band(noon, 50, 58));
        output.WriteLine($"noon: top {noonTop}, horizon {noonHorizon}");
        Assert.True(noonTop.Z > noonTop.X + 30, $"noon zenith {noonTop}");
        Assert.True(noonHorizon.X + noonHorizon.Y + noonHorizon.Z > noonTop.X + noonTop.Y + noonTop.Z, "horizon brighter than the zenith");

        // Sunset, looking west at the sun: a warm, bright horizon and the sun disc.
        var sunset = Draw(renderer, Sky.Sunset(), 90 + 10);
        var (sunsetTop, sunsetHorizon) = (Band(sunset, 0, 12), Band(sunset, 48, 60));
        output.WriteLine($"sunset: top {sunsetTop}, horizon {sunsetHorizon}");
        Assert.True(sunsetHorizon.X > sunsetHorizon.Z + 40, $"sunset horizon {sunsetHorizon}");
        Assert.Contains(Enumerable.Range(0, Width * 70), i => sunset.Rgba[i * 4] > 250 && sunset.Rgba[i * 4 + 1] > 245 && sunset.Rgba[i * 4 + 2] > 230);

        // Night under a full moon, looking south-east up at it: a dark blue sky, stars and the moon disc.
        var night = Draw(renderer, Sky.Night(), 195, elevation: -20, fov: 60);
        var nightSky = Band(night, 0, 40);
        output.WriteLine($"night: sky {nightSky}");
        Assert.True(nightSky.Z > nightSky.X && nightSky.Z is > 5 and < 90, $"night sky {nightSky}");
        var bright = Enumerable.Range(0, Width * 40).Count(i => night.Rgba[i * 4 + 2] > nightSky.Z + 60);
        output.WriteLine($"night: {bright} bright pixels (stars and moon) in the upper third");
        Assert.InRange(bright, 5, Width * 40 / 4);
        Assert.Empty(NativeGpu.Problems(renderer));
    }

    [SkippableFact]
    public void TheImageBasedLightingAndTheSunFollowTheSky()
    {
        using var renderer = NativeGpu.Create(output);
        renderer.Load(TestScenes.Box(), frameCamera: true);
        renderer.Lighting.Sky = Sky.Noon();
        var noon = Band(renderer.Render(Width, Height), 30, 100);
        var generated = renderer.Lighting.SkyEnvironments;
        renderer.Lighting.Sky.TimeOfDay = 18.9f;
        // Offscreen renders are exact: the moved sun generates the map again at once.
        var evening = Band(renderer.Render(Width, Height), 30, 100);
        output.WriteLine($"box at noon {noon}, at 18.9 h {evening}; {renderer.Lighting.SkyEnvironments} environments");
        Assert.Equal(generated + 1, renderer.Lighting.SkyEnvironments);
        // Warmer light: more red than blue relative to noon.
        Assert.True(evening.X / Math.Max(evening.Z, 1) > 1.2f * noon.X / Math.Max(noon.Z, 1), $"{noon} -> {evening}");
        // The same time again generates nothing.
        renderer.Render(Width, Height);
        Assert.Equal(generated + 1, renderer.Lighting.SkyEnvironments);
        Assert.Empty(NativeGpu.Problems(renderer));
    }

    [SkippableFact]
    public void TurningTheSkyOffRestoresTheLightingExactly()
    {
        using var renderer = NativeGpu.Create(output);
        renderer.Load(TestScenes.Box(), frameCamera: true);
        var before = renderer.Render(Width, Height);
        renderer.Lighting.Sky = Sky.Sunset();
        var sky = renderer.Render(Width, Height);
        Assert.True(sky.Compare(before).MeanDifference > 5);
        renderer.Lighting.Sky = null;
        Assert.Equal(before.Rgba, renderer.Render(Width, Height).Rgba);
        Assert.Empty(NativeGpu.Problems(renderer));
    }
}
