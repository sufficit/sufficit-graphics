using Sufficit.Graphics.WebGpu;
using Sufficit.Graphics.WebGpu.Native;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

/// <summary>
/// C22 on the GPU: scene pipelines are kept per variant of the scene's shader features. An offscreen frame compiles a
/// missing variant before drawing (exact images); a window compiles it in the background and prepares the likely variants
/// (header word 42), so a hidden light turned on swaps pipelines instead of compiling them in that frame.
/// </summary>
[Trait(TestCategory.Name, TestCategory.Gpu)]
[Collection(GpuCollection.Name)]
public class NativePipelineVariantTests(ITestOutputHelper output)
{
    [SkippableFact]
    public void AnOffscreenFrameCompilesTheVariantItNeedsBeforeDrawing()
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { Ground = false });
        renderer.Load(TestScenes.Box());
        renderer.Render(32, 32);
        renderer.Lighting.DebugView = DebugView.BaseColor;
        var image = renderer.Render(64, 64);
        var at = (32 * 64 + 32) * 4;
        // sRGB-encoded base colour (0.8, 0.1, 0.1): the debug view is already drawn, not the shaded box.
        Assert.Equal([231, 89, 89], image.Rgba[at..(at + 3)]);
        var compilations = renderer.PipelineCompilations;
        foreach (var c in compilations) output.WriteLine(c.ToString());
        Assert.Equal(2, compilations.Count);
        Assert.All(compilations, c => Assert.False(c.Background));
        Assert.Equal((uint)ShaderFeatures.DebugViews, compilations[1].Features & (uint)ShaderFeatures.DebugViews);
        Assert.Empty(renderer.Diagnostics);
    }

    [SkippableFact]
    public void AHiddenLightIsPreparedSoTurningItOnCompilesNothing()
    {
        using var window = NativeGpu.Create(output, new NativeRendererOptions { Ground = false });
        window.AsyncPipelines = true;
        var (scene, lamp) = BoxWithHiddenLamp();
        window.Load(scene);
        // The likely variant (local lights and their shadows) compiles in the background while frames keep coming.
        var likely = (uint)(ShaderFeatures.LocalLights | ShaderFeatures.LocalShadows);
        // Bounded by time, not frames: with cached shadow maps (C25) a frame on WARP is short enough that 600 of them ended
        // before the background compile did.
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (clock.Elapsed < TimeSpan.FromSeconds(90) && !window.PipelineCompilations.Any(c => c.Background && (c.Features & likely) == likely))
            window.Render(16, 16);
        foreach (var c in window.PipelineCompilations) output.WriteLine(c.ToString());
        Assert.Contains(window.PipelineCompilations, c => c.Background && (c.Features & likely) == likely);
        var before = window.PipelineCompilations.Count;

        lamp.Visible = true;
        var shown = window.Render(64, 64);
        // Turning the lamp on swapped in the prepared variant: no compilation before that frame, and the frame is exact.
        Assert.DoesNotContain(window.PipelineCompilations.Skip(before), c => !c.Background);
        using var exact = NativeGpu.Create(output, new NativeRendererOptions { Ground = false });
        var (reference, referenceLamp) = BoxWithHiddenLamp();
        referenceLamp.Visible = true;
        exact.Load(reference);
        Assert.Equal(exact.Render(64, 64).Rgba, shown.Rgba);
        Assert.Empty(window.Diagnostics);
    }

    private static (Scene Scene, Node Lamp) BoxWithHiddenLamp()
    {
        var scene = TestScenes.Box();
        var lamp = new Node("lamp") { Visible = false, Translation = new Vector3(0, 1.5f, 1.5f), Light = new Light { Kind = LightKind.Point, Intensity = 30, Range = 8 } };
        scene.Nodes[0].AddChild(lamp);
        return (scene, lamp);
    }
}
