using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

/// <summary>C34: raw images reach the executors with their GPU format named by C#, and edits are written in place.</summary>
public class RawTextureTests
{
    private static (Scene Scene, Image Image, Material Material) Chunk(ImagePixelFormat format = ImagePixelFormat.Rgba8, int size = 8)
    {
        var image = Image.FromPixels(size, size, new byte[size * size * Image.BytesPerTexel(format)], format);
        var material = new Material { BaseColorTexture = new TextureReference { Texture = new Texture { Image = image } } };
        var scene = new Scene();
        scene.Add(new Node("chunk") { Mesh = MeshBuilder.ToMesh("chunk", MeshBuilder.Grid(4, 4, 4, material)) });
        return (scene, image, material);
    }

    [Theory]
    [InlineData(ImagePixelFormat.Rgba8, true, "rgba8unorm-srgb", 4)]
    [InlineData(ImagePixelFormat.Rgba8, false, "rgba8unorm", 4)]
    [InlineData(ImagePixelFormat.Rgba16Float, true, "rgba16float", 8)]
    [InlineData(ImagePixelFormat.R8, false, "r8unorm", 1)]
    public void TheMimeTypeNamesTheFormatAndTexelSize(ImagePixelFormat format, bool srgb, string gpuFormat, int texelBytes)
    {
        var mime = RawTexels.Mime(format, srgb);
        Assert.True(RawTexels.TryParse(mime, out var parsed, out var bytes));
        Assert.Equal((gpuFormat, texelBytes), (parsed, bytes));
        Assert.False(RawTexels.TryParse("image/png", out _, out _));
        Assert.False(RawTexels.TryParse("application/x-sufficit-texels;format=rgba8unorm", out _, out _));
    }

    [Fact]
    public void PlansSendTheTexelsAndHalveOversizedImages()
    {
        var image = Image.FromPixels(4, 2, Enumerable.Range(0, 32).Select(i => (byte)(i * 4)).ToArray());
        var (data, mime, width, height) = TextureSizeLimit.Plan(1, image, true, 8192, WebGpuDiagnosticSource.Browser, out var diagnostic);
        Assert.Null(diagnostic);
        Assert.True(data.Equals(image.Data));
        Assert.Equal((RawTexels.Mime(ImagePixelFormat.Rgba8, true), 4, 2), (mime, width, height));
        (data, _, width, height) = TextureSizeLimit.Plan(1, image, true, 2, WebGpuDiagnosticSource.Browser, out diagnostic);
        Assert.Equal((2, 1, 8), (width, height, data.Length));
        Assert.Equal(WebGpuDiagnosticCode.TextureTooLarge, diagnostic!.Code);
        // The box filter of texels 0, 1, 4 and 5 (channel 0: 0, 16, 64, 80).
        Assert.Equal(40, data.Span[0]);
        var halves = new Half[2 * 2 * 4];
        for (var i = 0; i < halves.Length; i++) halves[i] = (Half)i;
        var hdr = Image.FromPixels(2, 2, System.Runtime.InteropServices.MemoryMarshal.AsBytes(halves.AsSpan()), ImagePixelFormat.Rgba16Float);
        (data, _, width, height) = TextureSizeLimit.Plan(1, hdr, false, 1, WebGpuDiagnosticSource.Native, out _);
        Assert.Equal((1, 1), (width, height));
        Assert.Equal((Half)6, System.Runtime.InteropServices.MemoryMarshal.Cast<byte, Half>(data.Span)[0]);
    }

    [Fact]
    public void MemoryIsCountedAtTheTexelSize()
    {
        Assert.Equal(TextureFootprint.MipChain(64, 32, 0, 4), TextureFootprint.Bytes(Image.FromPixels(64, 32, new byte[64 * 32 * 4])));
        Assert.Equal(TextureFootprint.MipChain(64, 32, 0, 8), TextureFootprint.Bytes(Image.FromPixels(64, 32, new byte[64 * 32 * 8], ImagePixelFormat.Rgba16Float)));
        Assert.Equal(TextureFootprint.MipChain(16, 8, 0, 1), TextureFootprint.Bytes(Image.FromPixels(64, 32, new byte[64 * 32], ImagePixelFormat.R8), 16));
        var (scene, _, _) = Chunk(size: 32);
        var resources = new GpuResources(scene, scene.Water);
        var memory = new GpuMemoryEstimator().Estimate(resources, null, 0, 0, 1, 1024, 0);
        Assert.Equal(TextureFootprint.MipChain(32, 32, 0, 4), memory.Textures);
    }

    [Fact]
    public void EditedPixelsBecomeOneUpdateOfTheSameTexture()
    {
        var (scene, image, _) = Chunk();
        var resources = new GpuResources(scene, scene.Water);
        var frame = new FrameBuilder(scene, resources, scene);
        var (camera, lighting) = (new OrbitCamera { Radius = 8 }, new SceneLighting { Environment = null });
        frame.BuildPacket(camera, 1, lighting);
        Assert.Single(resources.Textures);
        Assert.Empty(resources.PendingTextureUpdates);
        image.SetPixels(new byte[8 * 8 * 4]);
        image.MarkPixelsChanged();
        frame.BuildPacket(camera, 1, lighting);
        Assert.Equal([0], resources.PendingTextureUpdates);
        // Still one texture and the same material: nothing else is uploaded again.
        Assert.Single(resources.Textures);
        Assert.Empty(resources.ChangedMaterials);
        resources.PendingTextureUpdates.Clear();
        frame.BuildPacket(camera, 1, lighting);
        Assert.Empty(resources.PendingTextureUpdates);
    }

    [Fact]
    public void UpdatesAreDetectedWithoutAllocating()
    {
        var (scene, image, _) = Chunk(size: 64);
        var resources = new GpuResources(scene, scene.Water);
        var frame = new FrameBuilder(scene, resources, scene);
        var (camera, lighting) = (new OrbitCamera { Radius = 8 }, new SceneLighting { Environment = null });
        var texels = new byte[64 * 64 * 4];
        for (var i = 0; i < 5; i++) { image.SetPixels(texels); frame.BuildPacket(camera, 1, lighting); resources.PendingTextureUpdates.Clear(); }
        var least = long.MaxValue;
        for (var round = 0; round < 3; round++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 20; i++)
            {
                texels[i] = (byte)i;
                image.SetPixels(texels);
                frame.BuildPacket(camera, 1, lighting);
                resources.PendingTextureUpdates.Clear();
            }
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.Equal(0, least);
    }

    [Fact]
    public void RemovedChunksStopBeingWatched()
    {
        var (scene, image, _) = Chunk();
        var resources = new GpuResources(scene, scene.Water);
        var frame = new FrameBuilder(scene, resources, scene);
        var (camera, lighting) = (new OrbitCamera { Radius = 8 }, new SceneLighting { Environment = null });
        frame.BuildPacket(camera, 1, lighting);
        image.MarkPixelsChanged();
        scene.Nodes.Clear();
        scene.Add(new Node("other") { Mesh = MeshBuilder.ToMesh("box", MeshBuilder.Box(System.Numerics.Vector3.One)) });
        frame.BuildPacket(camera, 1, lighting);
        Assert.True(resources.IsTextureReleased(0));
        Assert.Empty(resources.PendingTextureUpdates);
    }

    [Fact]
    public async Task CapturesRecordRawTexturesAndUpdates()
    {
        var (scene, image, _) = Chunk(ImagePixelFormat.R8);
        var resources = new GpuResources(scene, scene.Water);
        var frame = new FrameBuilder(scene, resources, scene);
        frame.Sync();
        var recorder = new FrameRecorder(1, 1, 512, "native", "test");
        recorder.Snapshot(resources, 1, resources.Materials.Count, resources.Meshes.Count, resources.Pipelines.Count, null, 8192);
        recorder.TextureUpdate(0, image.Data.Span, RawTexels.Mime(ImagePixelFormat.R8, false), 8, 8);
        recorder.Frame(8, 8, true, frame.BuildPacket(new OrbitCamera(), 1, new SceneLighting { Environment = null }, true));
        var target = new RecordingCaptureTarget();
        FrameCapture.Read((await recorder.Completion).ToArray()).Replay(target);
        Assert.Contains("texture 0", target.Calls);
        Assert.Contains("update 0 8x8 64", target.Calls);
    }

    [Fact]
    public void TheInspectorDescribesRawImages()
    {
        var (_, _, material) = Chunk(ImagePixelFormat.Rgba16Float, 16);
        Assert.Equal("16×16 raw Rgba16Float, uv0", SceneInspection.Texture(material.BaseColorTexture!));
    }
}
