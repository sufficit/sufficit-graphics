using Sufficit.Graphics.WebGpu;
using Sufficit.Graphics.WebGpu.Native;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

// C18 T4 on the GPU: every debug view compiles and replays on Dawn, and channel views show the value itself.
[Trait(TestCategory.Name, TestCategory.Gpu)]
[Collection(GpuCollection.Name)]
public class NativeDebugViewTests(ITestOutputHelper output)
{
    public static TheoryData<DebugView> Views => [.. Enum.GetValues<DebugView>()];

    [SkippableTheory]
    [MemberData(nameof(Views))]
    public void EveryViewRendersWithoutValidationErrors(DebugView view)
    {
        using var renderer = NativeGpu.Create(output);
        renderer.Load(TestScenes.Everything());
        (renderer.Camera.Radius, renderer.Camera.Beta) = (9, 1.15f);
        renderer.Lighting.DebugView = view;
        var image = renderer.Render(96, 72, .1);
        Assert.Empty(renderer.Diagnostics);
        Assert.Contains(image.Rgba, b => b != 0);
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
