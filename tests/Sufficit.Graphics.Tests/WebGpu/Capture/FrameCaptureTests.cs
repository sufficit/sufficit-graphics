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
    public async Task TheShaderModuleVariantRoundTrips()
    {
        // C26: version 3 records the modules the recording renderer decided at creation (the mobile profile's 4-tap local
        // shadows, the f16 scene module), so a replay compiles the same ones.
        var recorder = new FrameRecorder(1, 4, 1024, "browser", "arm bifrost", localShadowTaps: 4, halfPrecision: true);
        recorder.Clear();
        recorder.Frame(8, 8, true, new byte[16]);
        var bytes = (await recorder.Completion).ToArray();
        var capture = FrameCapture.Read(bytes);
        Assert.Equal((3, 4, 1024, 4, true, "browser", "arm bifrost", 1), (capture.Version, capture.SampleCount, capture.ShadowMapSize,
            capture.LocalShadowTaps, capture.HalfPrecision, capture.Source, capture.Adapter, capture.Frames));
        Assert.Equal(32, capture.FogSteps);
        Assert.Contains("PCF 4, f16", capture.ToString(), StringComparison.Ordinal);

        // The defaults: 16 taps, full precision; any other tap count is written as one of the two filters.
        recorder = new FrameRecorder(1, 1, 512, "native", "x", localShadowTaps: 9);
        recorder.Clear();
        recorder.Frame(8, 8, true, new byte[16]);
        capture = FrameCapture.Read((await recorder.Completion).ToArray());
        Assert.Equal((16, false), (capture.LocalShadowTaps, capture.HalfPrecision));

        // A bad flag or tap count is a corrupt file.
        var bad = (byte[])bytes.Clone();
        bad[24] = 7;
        Assert.Throws<InvalidDataException>(() => FrameCapture.Read(bad));
        bad = (byte[])bytes.Clone();
        bad[20] = 5;
        Assert.Throws<InvalidDataException>(() => FrameCapture.Read(bad));
    }

    [Fact]
    public async Task VersionTwoFilesStillLoadWithTheDefaultModules()
    {
        var recorder = new FrameRecorder(1, 4, 1024, "browser", "arm bifrost", localShadowTaps: 4, halfPrecision: true);
        recorder.Clear();
        var packet = Enumerable.Range(0, 16).Select(i => (byte)i).ToArray();
        recorder.Frame(8, 6, true, packet);
        var old = CaptureFiles.ToVersion2((await recorder.Completion).ToArray());
        var capture = FrameCapture.Read(old);
        // Version 2 recorded no module variant: 16 taps in full precision, what its recorders compiled by default.
        Assert.Equal((2, 4, 1024, 16, false, "browser", "arm bifrost"), (capture.Version, capture.SampleCount, capture.ShadowMapSize,
            capture.LocalShadowTaps, capture.HalfPrecision, capture.Source, capture.Adapter));
        Assert.Equal(32, capture.FogSteps);
        Assert.Contains("version 2", capture.ToString(), StringComparison.Ordinal);
        var target = new RecordingCaptureTarget();
        capture.Replay(target);
        Assert.Equal(["clear", "frame 0"], target.Calls);
        Assert.Equal(packet, target.Frames[0].Packet);
        Assert.Equal((8, 6), capture.LastFrameSize);
        // Older versions are rejected.
        var older = (byte[])old.Clone();
        older[8] = 1;
        Assert.Contains("versions 2 to 4", Assert.Throws<InvalidDataException>(() => FrameCapture.Read(older)).Message);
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
