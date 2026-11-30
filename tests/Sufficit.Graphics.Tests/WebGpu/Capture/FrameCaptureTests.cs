using Sufficit.Graphics.Assets;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

// C18 T9: a frame capture (.sgcap) holds what the executor received (resources, environment, packets) and reads back
// record for record.
public class FrameCaptureTests
{
    [Fact]
    public async Task ASnapshotAndTwoFramesReadBackRecordForRecord()
    {
        var scene = TestScenes.Everything();
        var resources = new GpuResources(scene, scene.Water);
        var frame = new FrameBuilder(scene, resources, scene);
        frame.Sync();
        var environment = EnvironmentUpload.Prepare(EnvironmentMap.Neutral(64, 32));
        var recorder = new FrameRecorder(2, 4, 1024, "native", "test adapter");
        recorder.Snapshot(resources, resources.Textures.Count, resources.Materials.Count, resources.Meshes.Count, resources.Pipelines.Count, environment, 8192);
        var camera = new OrbitCamera { Radius = 9 };
        var lighting = new SceneLighting();
        Assert.True(recorder.TakeFull());
        Assert.False(recorder.TakeFull());
        var first = frame.BuildPacket(camera, 1.5f, lighting, true).ToArray();
        Assert.False(recorder.Frame(96, 64, true, first));
        Assert.False(recorder.Completion.IsCompleted);
        camera.Rotate(40, 0);
        var second = frame.BuildPacket(camera, 1.5f, lighting, false).ToArray();
        Assert.True(recorder.Frame(96, 64, false, second));
        var capture = await recorder.Completion;

        Assert.Equal((4, 1024, "native", "test adapter", 2, (96, 64)), (capture.SampleCount, capture.ShadowMapSize, capture.Source, capture.Adapter, capture.Frames, capture.LastFrameSize));
        var target = new RecordingCaptureTarget();
        FrameCapture.Read(capture.ToArray()).Replay(target);
        Assert.Equal(["clear", "environment"], target.Calls.Take(2));
        Assert.Equal(resources.Textures.Count, target.Calls.Count(c => c.StartsWith("texture ", StringComparison.Ordinal)));
        Assert.Equal(resources.Materials.Count, target.Calls.Count(c => c.StartsWith("material ", StringComparison.Ordinal)));
        Assert.Equal(resources.Meshes.Count, target.Calls.Count(c => c.StartsWith("mesh ", StringComparison.Ordinal)));
        Assert.Equal(resources.Pipelines.Count, target.Calls.Count(c => c.StartsWith("pipeline ", StringComparison.Ordinal)));
        Assert.Equal(["frame 0", "frame 1"], target.Calls.TakeLast(2));
        Assert.Equal(first, target.Frames[0].Packet);
        Assert.Equal(second, target.Frames[1].Packet);
        Assert.Equal((96, 64, true), (target.Frames[0].Width, target.Frames[0].Height, target.Frames[0].Full));
        Assert.False(target.Frames[1].Full);
        Assert.Equal(environment.Equirect, target.LastEnvironment!.Equirect);
        Assert.Equal(environment.Roughness, target.LastEnvironment.Roughness);
        Assert.Equal(environment.Lut, target.LastEnvironment.Lut);
    }

    [Fact]
    public async Task FilesThatAreNotCapturesAreRejected()
    {
        var recorder = new FrameRecorder(1, 1, 512, "browser", "x");
        recorder.Clear();
        recorder.Frame(8, 8, true, new byte[16]);
        var bytes = (await recorder.Completion).ToArray();
        Assert.Equal(1, FrameCapture.Read(bytes).Frames);

        Assert.Throws<InvalidDataException>(() => FrameCapture.Read([1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12]));
        var otherVersion = (byte[])bytes.Clone();
        otherVersion[8] = 99;
        Assert.Contains("version 99", Assert.Throws<InvalidDataException>(() => FrameCapture.Read(otherVersion)).Message);
        Assert.Throws<InvalidDataException>(() => FrameCapture.Read(bytes[..^10]));
        // The packet's length (the 4 bytes before its 16 bytes and the end marker) far beyond the file.
        var corrupt = (byte[])bytes.Clone();
        corrupt[^18] = 0x7F;
        Assert.Throws<InvalidDataException>(() => FrameCapture.Read(corrupt));
    }

    [Fact]
    public void ACaptureNeedsAFrame()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new FrameRecorder(0, 1, 512, "native", "x"));
        var recorder = new FrameRecorder(1, 1, 512, "native", "x");
        recorder.Cancel();
        Assert.True(recorder.Completion.IsCanceled);
    }
}
