using System.Numerics;
using Sufficit.Graphics.Viewer;
using Sufficit.Graphics.WebGpu;
using Sufficit.Graphics.WebGpu.Native;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

/// <summary>
/// C33 on the GPU: the sky's lower quality levels (<see cref="SkyQuality"/>, the mobile default <c>Medium</c>) render noon,
/// sunset and night close to <c>High</c>, which stays the image of C27.
/// </summary>
[Trait(TestCategory.Name, TestCategory.Gpu)]
[Collection(GpuCollection.Name)]
public class NativeSkyQualityTests(ITestOutputHelper output)
{
    private const int Width = 192, Height = 128;

    private static readonly (Sky Sky, float Azimuth, float Elevation)[] Views =
        [(Sky.Noon(), 180, 4), (Sky.Sunset(), 100, 4), (Sky.Night(), 195, -20)];

    private RenderedImage[] RenderAll(SkyQuality quality)
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SkyQuality = quality });
        Assert.Equal(quality, renderer.Quality.SkyQuality);
        renderer.Load(ForestDemo.Create(16), frameCamera: false);
        var images = new RenderedImage[Views.Length];
        for (var i = 0; i < Views.Length; i++)
        {
            var (sky, azimuth, elevation) = Views[i];
            renderer.Lighting.Sky = sky;
            var camera = renderer.Camera;
            (camera.Target, camera.Radius, camera.FieldOfView) = (new Vector3(0, 3, 0), 30, 70 * MathF.PI / 180);
            (camera.Alpha, camera.Beta, camera.Near, camera.Far) = (MathF.PI / 2 - azimuth * MathF.PI / 180, MathF.PI / 2 - elevation * MathF.PI / 180, .3f, 3000);
            images[i] = renderer.Render(Width, Height);
        }
        Assert.Empty(NativeGpu.Problems(renderer));
        return images;
    }

    [SkippableFact]
    public void LowerLevelsStayCloseToHigh()
    {
        var high = RenderAll(SkyQuality.High);
        var medium = RenderAll(SkyQuality.Medium);
        var low = RenderAll(SkyQuality.Low);
        for (var i = 0; i < Views.Length; i++)
        {
            var (m, l) = (medium[i].Compare(high[i]), low[i].Compare(high[i]));
            output.WriteLine($"{Views[i].Sky.TimeOfDay} h: medium {m}, low {l}");
            // Medium: a slightly softer horizon and halo; Low: visibly softer, still the same sky.
            Assert.True(m.MeanDifference < 1.5 && m.OffShare < .01, $"medium at {Views[i].Sky.TimeOfDay} h: {m}");
            Assert.True(l.MeanDifference < 5 && l.OffShare < .1, $"low at {Views[i].Sky.TimeOfDay} h: {l}");
            Assert.True(m.MeanDifference > 0, "the level is in use");
        }
    }
}
