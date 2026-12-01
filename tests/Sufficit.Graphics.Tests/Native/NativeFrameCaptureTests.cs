using Sufficit.Graphics.WebGpu;
using Sufficit.Graphics.WebGpu.Native;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

// C18 T9 on the GPU: a capture replays headless, without the scene, into the same image. C26: with the same shader modules.
[Trait(TestCategory.Name, TestCategory.Gpu)]
[Collection(GpuCollection.Name)]
public class NativeFrameCaptureTests(ITestOutputHelper output)
{
    [SkippableFact]
    public async Task AReplayDrawsTheRecordedFrames()
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 4, ShadowMapSize = 512 });
        renderer.Load(TestScenes.Everything());
        (renderer.Camera.Radius, renderer.Camera.Beta) = (9, 1.15f);
        renderer.Render(96, 72, .1);
        // Recording starts mid-session: the snapshot stands in for everything uploaded before.
        var recording = renderer.CaptureAsync(frames: 2);
        renderer.Render(96, 72, .1);
        renderer.Camera.Rotate(60, 10);
        var expected = renderer.Render(96, 72, .1);
        Assert.True(recording.IsCompletedSuccessfully);
        var capture = FrameCapture.Read((await recording).ToArray());
        output.WriteLine(capture.ToString());
        Assert.Equal((2, (96, 72), "native"), (capture.Frames, capture.LastFrameSize, capture.Source));

        // Another renderer, which never saw the scene.
        using var replayer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1 });
        var image = replayer.Replay(capture);
        var difference = expected.Compare(image);
        output.WriteLine($"replay against the live frame: mean {difference.MeanDifference:0.00}, {difference.OffShare:P2} off");
        Assert.Equal(0, difference.MeanDifference, 2);
        Assert.Empty(replayer.Diagnostics);
        Assert.Empty(renderer.Diagnostics);
    }

    [SkippableFact]
    public async Task ACaptureStartedBeforeTheLoadRecordsTheUploads()
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1, Ground = false });
        var recording = renderer.CaptureAsync();
        renderer.Load(TestScenes.Box());
        renderer.Lighting.DebugView = DebugView.Wireframe;
        var expected = renderer.Render(64, 64);
        var image = renderer.Replay(await recording);
        Assert.Equal(0, expected.Compare(image).MeanDifference, 2);
        Assert.Empty(renderer.Diagnostics);
    }

    [SkippableFact]
    public async Task AFourTapCaptureReplaysTheSameModule()
    {
        // C26: the mobile local-shadow profile's 4-tap scene module is recorded in the capture, so the replay draws the live
        // frame byte for byte; the same file read as version 2 (no module variant) replays with 16 taps and differs.
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1, LocalShadowTaps = 4 });
        var scene = WebGpuSpotShadowTests.Lamps((new(2.5f, 3, 0), 60));
        scene.Nodes.First(n => n.Name == "crate").Translation = new(1, .5f, 0);
        renderer.Load(scene);
        (renderer.Camera.Target, renderer.Camera.Radius, renderer.Camera.Beta) = (new(.5f, 0, 0), 5, .6f);
        (renderer.Lighting.AmbientOcclusion, renderer.Lighting.EnvironmentIntensity) = (0, .1f);
        renderer.Render(160, 120);
        var recording = renderer.CaptureAsync();
        var expected = renderer.Render(160, 120);
        var capture = await recording;
        output.WriteLine(capture.ToString());
        Assert.Equal((4, false), (capture.LocalShadowTaps, capture.HalfPrecision));

        using var replayer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1 });
        Assert.Equal(16, replayer.Quality.LocalShadowTaps);
        Assert.Equal(expected.Rgba, replayer.Replay(capture).Rgba);
        var sixteen = replayer.Replay(FrameCapture.Read(CaptureFiles.ToVersion2(capture.ToArray())));
        var difference = sixteen.Compare(expected);
        output.WriteLine($"the same capture replayed with 16 taps: mean {difference.MeanDifference:0.000}, {difference.OffShare:P2} off");
        Assert.NotEqual(expected.Rgba, sixteen.Rgba);
        Assert.Empty(replayer.Diagnostics);
        Assert.Empty(renderer.Diagnostics);
    }

    [SkippableFact]
    public async Task AHalfPrecisionCaptureReplaysTheSameModule()
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1, HalfPrecision = true });
        Skip.IfNot(renderer.HalfPrecision, $"{renderer.Adapter} has no shader-f16.");
        renderer.Load(TestScenes.Everything());
        (renderer.Camera.Radius, renderer.Camera.Beta) = (9, 1.15f);
        renderer.Render(96, 72);
        var recording = renderer.CaptureAsync();
        var expected = renderer.Render(96, 72);
        var capture = await recording;
        Assert.True(capture.HalfPrecision);

        // A replaying renderer with shader-f16 compiles the f16 module: the same bytes.
        using var half = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1, HalfPrecision = true });
        Assert.Equal(expected.Rgba, half.Replay(capture).Rgba);
        Assert.Empty(half.Diagnostics);
        // One without it replays in full precision and says so.
        using var full = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1 });
        var image = full.Replay(capture);
        Assert.True(image.Compare(expected).MeanDifference < .5);
        Assert.Contains(full.Diagnostics, d => d.Severity == WebGpuDiagnosticSeverity.Warning && d.Detail == "shader-f16");
    }
}
