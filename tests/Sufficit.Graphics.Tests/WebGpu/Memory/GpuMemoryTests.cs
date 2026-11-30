using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.WebGpu;
using Sufficit.Graphics.WebGpu.Native;

namespace Sufficit.Graphics.Tests;

// C18 T5: GPU memory is estimated in C# from what the renderer already decided; these pin the formulas.
public class GpuMemoryTests
{
    [Fact]
    public void ImageHeadersGiveTheSizeWithoutDecoding()
    {
        Assert.Equal((300, 200), Size(PngEncoder.Encode(300, 200, new byte[300 * 200 * 4]), "image/png"));
        // JPEG: an APP0 segment, then SOF0 with height 0x0123 and width 0x0456.
        byte[] jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x04, 0x4A, 0x46, 0xFF, 0xC0, 0x00, 0x11, 0x08, 0x01, 0x23, 0x04, 0x56, 0x03, 0, 0, 0, 0, 0, 0];
        Assert.Equal((0x456, 0x123), Size(jpeg, "image/jpeg"));
        // WebP lossless: 14-bit width - 1 and height - 1 after the signature byte.
        var webp = new byte[30];
        "RIFF"u8.CopyTo(webp); "WEBPVP8L"u8.CopyTo(webp.AsSpan(8));
        BitConverter.GetBytes((uint)(639 | 479 << 14)).CopyTo(webp, 21);
        Assert.Equal((640, 480), Size(webp, "image/webp"));
        var bmp = new byte[26];
        "BM"u8.CopyTo(bmp); BitConverter.GetBytes(64).CopyTo(bmp, 18); BitConverter.GetBytes(-32).CopyTo(bmp, 22);
        Assert.Equal((64, 32), Size(bmp, "image/bmp"));
        Assert.Equal((0, 0), Size([1, 2, 3], "image/png"));
    }

    [Fact]
    public void DecodedTexturesAreRgba8WithAFullMipChainAndKtx2IsCountedInBlocks()
    {
        var png = PngEncoder.Encode(4, 2, new byte[4 * 2 * 4]);
        // 4x2, 2x1, 1x1 at 4 bytes.
        Assert.Equal((8 + 2 + 1) * 4, TextureFootprint.Bytes(png, "image/png"));
        var ktx2 = new byte[48];
        byte[] identifier = [0xAB, 0x4B, 0x54, 0x58, 0x20, 0x32, 0x30, 0xBB, 0x0D, 0x0A, 0x1A, 0x0A];
        identifier.CopyTo(ktx2, 0);
        BitConverter.GetBytes(16u).CopyTo(ktx2, 20); BitConverter.GetBytes(16u).CopyTo(ktx2, 24); BitConverter.GetBytes(3u).CopyTo(ktx2, 40);
        // Basis (vkFormat 0): 16x16, 8x8, 4x4 in 4x4 blocks of 16 bytes.
        Assert.Equal((16 + 4 + 1) * 16, TextureFootprint.Bytes(ktx2, "image/ktx2"));
        Assert.Equal(0, TextureFootprint.Bytes([0, 1, 2], "application/octet-stream"));
    }

    [Fact]
    public void TheEstimateFollowsTheResourcesTargetsShadowsAndEnvironment()
    {
        var scene = TestScenes.Box();
        var texture = new Texture { Image = new Image { Data = PngEncoder.Encode(8, 8, new byte[8 * 8 * 4]), MimeType = "image/png" } };
        scene.Nodes[0].Mesh!.Primitives[0].Material!.BaseColorTexture = new TextureReference { Texture = texture };
        var resources = new GpuResources(scene);
        var frame = new FrameBuilder(scene, resources);
        var lighting = new SceneLighting();
        frame.Build(new OrbitCamera(), 1, lighting);
        var memory = new GpuMemoryEstimator().Estimate(resources, frame, 100, 50, 4, 2048, 0);

        Assert.Equal(TextureFootprint.MipChain(8, 8, 0, 4), memory.Textures);
        var box = scene.Nodes[0].Mesh!.Primitives[0];
        Assert.Equal(box.VertexCount * 104L + box.Indices!.Length * 4L, memory.Meshes);
        Assert.True(memory.Buffers > (long)frame.SlotCapacity * FrameBuilder.ObjectWords * 4);
        // Depth and colour at 4 samples, the resolved HDR target, the opaque copy, the half-size mirror, bloom and the
        // full-resolution ambient occlusion target (rg16float).
        var targets = 100 * 50 * (4 * 4 + 8 * 4 + 8) + TextureFootprint.MipChain(100, 50, 0, 8) + 50 * 25 * 12 + TextureFootprint.MipChain(50, 25, 6, 8)
            + 100 * 50 * 4;
        Assert.Equal(targets, memory.RenderTargets);
        // The default sun casts into four 2048 cascade layers in 16 bits; without spot or point lights their arrays are
        // never allocated.
        Assert.Equal(2048L * 2048 * 4 * 2, memory.ShadowMaps);
        Assert.Equal(memory.Textures + memory.Meshes + memory.Buffers + memory.RenderTargets + memory.ShadowMaps, memory.Total);
        Assert.Contains("MiB", memory.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void TheEnvironmentIsTheSpecularCubeAndTheLut()
    {
        var upload = EnvironmentUpload.Prepare(EnvironmentMap.Neutral());
        long cube = 0;
        for (var size = upload.SpecularSize; cube == 0 || size >= upload.SpecularSize >> (upload.Roughness.Length - 1); size /= 2) cube += 6L * size * size * 8;
        Assert.Equal(cube + upload.LutSize * upload.LutSize * 8L, GpuMemoryEstimator.EnvironmentBytes(upload));
    }

    [Fact]
    public void ReleasedResourcesLeaveTheEstimate()
    {
        var scene = TestScenes.Box();
        var resources = new GpuResources(scene);
        var estimator = new GpuMemoryEstimator();
        var before = estimator.Estimate(resources, null, 0, 0, 1, 2048, 0);
        resources.Collect([]);
        var after = estimator.Estimate(resources, null, 0, 0, 1, 2048, 0);
        Assert.True(before.Meshes > 0);
        Assert.Equal(0, after.Meshes);
        Assert.Equal(0, after.RenderTargets);
    }

    private static (int, int) Size(byte[] data, string mime) =>
        TextureFootprint.TryReadSize(data, mime, out var width, out var height) ? (width, height) : (0, 0);
}
