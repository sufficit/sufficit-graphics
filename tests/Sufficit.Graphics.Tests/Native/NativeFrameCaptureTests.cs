using Sufficit.Graphics.WebGpu;
using Sufficit.Graphics.WebGpu.Native;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

// C18 T9 on the GPU: a capture replays headless, without the scene, into the same image.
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
}
