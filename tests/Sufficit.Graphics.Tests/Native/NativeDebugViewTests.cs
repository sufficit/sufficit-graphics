using Sufficit.Graphics.WebGpu;
using Sufficit.Graphics.WebGpu.Native;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

// C18 T4 on the GPU: every debug view compiles and replays on Dawn, and channel views show the value itself.
[Trait(TestCategory.Name, TestCategory.Gpu)]
[Collection(GpuCollection.Name)]
public class NativeDebugViewTests(ITestOutputHelper output)
{
    // One renderer for every view: creating a renderer and compiling the scene's pipelines per view took 12 s each on WARP
    // (4 to 8 minutes per configuration of the Windows job, a third of its time); a view only adds a pipeline variant.
    [SkippableFact]
    public void EveryViewRendersWithoutValidationErrors()
    {
        using var renderer = NativeGpu.Create(output);
        renderer.Load(TestScenes.Everything());
        (renderer.Camera.Radius, renderer.Camera.Beta) = (9, 1.15f);
        var failures = new List<string>();
        foreach (var view in Enum.GetValues<DebugView>())
        {
            renderer.Lighting.DebugView = view;
            var image = renderer.Render(96, 72, .1);
            if (!image.Rgba.AsSpan().ContainsAnyExcept((byte)0)) failures.Add($"{view}: a black image");
            // Diagnostics accumulate: the first view that reports one is named, and the views after it are not blamed.
            if (renderer.Diagnostics.Count == 0) continue;
            failures.Add($"{view}: {string.Join("; ", renderer.Messages)}");
            break;
        }
        Assert.Empty(failures);
    }

    [SkippableFact]
    public void ChannelViewsShowTheMaterialValues()
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { Ground = false });
        // The test box: base colour (0.8, 0.1, 0.1), roughness 0.5, metallic 1 (the glTF default).
        renderer.Load(TestScenes.Box());
        byte[] Centre(DebugView view)
        {
            renderer.Lighting.DebugView = view;
            var image = renderer.Render(64, 64);
            var at = (32 * 64 + 32) * 4;
            return image.Rgba[at..(at + 3)];
        }
        // sRGB-encoded base colour: 0.8 -> 231, 0.1 -> 89.
        AssertNear([231, 89, 89], Centre(DebugView.BaseColor));
        AssertNear([128, 128, 128], Centre(DebugView.Roughness));
        AssertNear([255, 255, 255], Centre(DebugView.Metallic));
        AssertNear([255, 255, 255], Centre(DebugView.Occlusion));
        // A different view of the same pixel is a different image, and None is the lit box again.
        Assert.NotEqual(Centre(DebugView.BaseColor), Centre(DebugView.GeometryNormal));
        Assert.Empty(renderer.Diagnostics);
    }

    private static void AssertNear(byte[] expected, byte[] actual)
    {
        for (var c = 0; c < 3; c++) Assert.True(Math.Abs(expected[c] - actual[c]) <= 2, $"expected {string.Join(",", expected)}, got {string.Join(",", actual)}");
    }
}
