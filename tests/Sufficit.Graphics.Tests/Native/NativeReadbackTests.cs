using Sufficit.Graphics.Assets;
using Sufficit.Graphics.WebGpu;
using Sufficit.Graphics.WebGpu.Native;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

/// <summary>C34 on the GPU: pixel readback of the output and of the linear scene target.</summary>
[Trait(TestCategory.Name, TestCategory.Gpu)]
[Collection(GpuCollection.Name)]
public class NativeReadbackTests(ITestOutputHelper output)
{
    [SkippableFact]
    public void TheOutputReadbackIsTheRenderedImage()
    {
        using var renderer = NativeGpu.Create(output);
        renderer.Load(TestScenes.Everything());
        // Nothing to read before the first frame.
        Assert.Throws<InvalidOperationException>(() => renderer.ReadPixels());
        var image = renderer.Render(96, 64);
        var pixels = renderer.ReadPixels();
        Assert.Equal((96, 64, ImagePixelFormat.Rgba8), (pixels.Width, pixels.Height, pixels.Format));
        Assert.Equal(image.Rgba, pixels.Data);
        // A region is the same pixels cropped; one beyond the edge is cut.
        var region = renderer.ReadPixels(new PixelRegion(10, 5, 20, 30));
        Assert.Equal((20, 30), (region.Width, region.Height));
        for (var y = 0; y < 30; y++)
            Assert.Equal(image.Rgba.AsSpan(((y + 5) * 96 + 10) * 4, 20 * 4).ToArray(), region.Data.AsSpan(y * 20 * 4, 20 * 4).ToArray());
        Assert.Equal((6, 64), (renderer.ReadPixels(new PixelRegion(90, 0, 100, 0)).Width, renderer.ReadPixels(new PixelRegion(90, 0, 100, 0)).Height));
        Assert.Empty(NativeGpu.Problems(renderer));
    }

    [SkippableFact]
    public void TheLinearSceneIsReadAtTheRenderSize()
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1 });
        renderer.Load(TestScenes.Box());
        (renderer.Lighting.Bloom, renderer.Lighting.AmbientOcclusion) = (0, 0);
        var image = renderer.Render(96, 64);
        var linear = renderer.ReadPixels(source: PixelSource.LinearScene);
        Assert.Equal((96, 64, ImagePixelFormat.Rgba16Float), (linear.Width, linear.Height, linear.Format));
        for (var y = 0; y < 64; y += 7)
            for (var x = 0; x < 96; x += 7)
            {
                var texel = linear.GetPixel(x, y);
                Assert.True(float.IsFinite(texel.X) && texel.X >= 0 && texel.Y >= 0 && texel.Z >= 0, $"({x}, {y}) {texel}");
            }
        // The red box at the centre is red in the linear scene too, and brighter than in the display encoding's dark end.
        var centre = linear.GetPixel(48, 32);
        output.WriteLine($"centre linear {centre}, display {image.Rgba[(32 * 96 + 48) * 4]}");
        Assert.True(centre.X > 2 * centre.Y, $"{centre}");
        var mean = linear.Average();
        Assert.True(mean.X > 0 && mean.W > 0, $"{mean}");
        // Under a render scale below 1 the scene target is smaller than the output.
        renderer.RenderScale = .5f;
        renderer.Render(96, 64);
        var small = renderer.ReadPixels(source: PixelSource.LinearScene);
        Assert.Equal((48, 32), (small.Width, small.Height));
        Assert.Equal((96, 64), (renderer.ReadPixels().Width, renderer.ReadPixels().Height));
    }

    [SkippableFact]
    public void TheReplayOfACaptureReadsTheSamePixels()
    {
        using var renderer = NativeGpu.Create(output);
        renderer.Load(TestScenes.Box());
        renderer.Render(64, 48);
        var capture = renderer.CaptureAsync();
        renderer.Render(64, 48);
        var replayed = renderer.Replay(capture.Result);
        Assert.Equal(renderer.ReadPixels().Data, replayed.Rgba);
    }
}
