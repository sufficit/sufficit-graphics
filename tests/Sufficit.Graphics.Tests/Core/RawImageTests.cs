using Sufficit.Graphics.Assets;
using Sufficit.Graphics.WebGpu.Native;

namespace Sufficit.Graphics.Tests;

/// <summary>C34: images of raw texels (no PNG encode) with in-place updates, and normal maps built from heights.</summary>
public class RawImageTests
{
    [Fact]
    public void FromPixelsKeepsTexelsSizeAndFormat()
    {
        var texels = Enumerable.Range(0, 3 * 2 * 4).Select(i => (byte)i).ToArray();
        var image = Image.FromPixels(3, 2, texels, name: "chunk");
        Assert.Equal((ImagePixelFormat.Rgba8, 3, 2, true, 0, "chunk"), (image.PixelFormat, image.Width, image.Height, image.IsRaw, image.Version, image.Name));
        Assert.Equal(texels, image.Data.ToArray());
        texels[0] = 99;
        Assert.Equal(0, image.Pixels[0]);
        Assert.Equal((1, 4, 8, 0), (Image.BytesPerTexel(ImagePixelFormat.R8), Image.BytesPerTexel(ImagePixelFormat.Rgba8),
            Image.BytesPerTexel(ImagePixelFormat.Rgba16Float), Image.BytesPerTexel(ImagePixelFormat.Encoded)));
        Assert.Throws<ArgumentException>(() => Image.FromPixels(3, 2, texels.AsSpan(1)));
        Assert.Throws<ArgumentException>(() => Image.FromPixels(2, 2, new byte[4], ImagePixelFormat.Encoded));
        Assert.Throws<ArgumentOutOfRangeException>(() => Image.FromPixels(0, 2, []));
        Assert.Throws<InvalidOperationException>(() => new Image().SetPixels([]));
        Assert.False(Image.FromRgba(1, 1, [1, 2, 3, 4]).IsRaw);
    }

    [Fact]
    public void SetPixelsWritesInPlaceWithoutAllocatingAndBumpsTheVersion()
    {
        var image = Image.FromPixels(64, 64, new byte[64 * 64 * 4]);
        var replacement = new byte[64 * 64 * 4];
        replacement[5] = 7;
        image.SetPixels(replacement);
        var array = image.Pixels.ToArray();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 10; i++) image.SetPixels(replacement);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(11, image.Version);
        Assert.Equal(7, image.Pixels[5]);
        image.Pixels[6] = 9;
        image.MarkPixelsChanged();
        Assert.Equal(12, image.Version);
        Assert.Throws<ArgumentException>(() => image.SetPixels(new byte[4]));
        Assert.Equal(array.Length, image.Data.Length);
    }

    [Fact]
    public void EncodePngConvertsEachFormat()
    {
        var rgba = RenderedImage.Decode(Image.FromPixels(2, 1, [10, 20, 30, 40, 50, 60, 70, 80]).EncodePng());
        Assert.Equal(new byte[] { 10, 20, 30, 40, 50, 60, 70, 80 }, rgba.Rgba);
        var grey = RenderedImage.Decode(Image.FromPixels(2, 1, [0, 200], ImagePixelFormat.R8).EncodePng());
        Assert.Equal(new byte[] { 0, 0, 0, 255, 200, 200, 200, 255 }, grey.Rgba);
        var halves = new Half[] { (Half)0.5f, (Half)2f, (Half)(-1f), (Half)1f };
        var hdr = RenderedImage.Decode(Image.FromPixels(1, 1, System.Runtime.InteropServices.MemoryMarshal.AsBytes(halves.AsSpan()), ImagePixelFormat.Rgba16Float).EncodePng());
        Assert.Equal(new byte[] { 128, 255, 0, 255 }, hdr.Rgba);
        Assert.Throws<InvalidOperationException>(() => Image.FromRgba(1, 1, [1, 2, 3, 4]).EncodePng());
    }

    [Fact]
    public void GltfExportWritesRawImagesAsPng()
    {
        var scene = new Scene();
        var material = new Material { BaseColorTexture = new TextureReference { Texture = new Texture { Image = Image.FromPixels(2, 2, new byte[16]) } } };
        scene.Add(new Node("quad") { Mesh = Geometry.MeshBuilder.ToMesh("quad", Geometry.MeshBuilder.Plane(1, 1, material)) });
        var read = Formats.Gltf.GltfReader.Read(Formats.Gltf.GltfWriter.ToGlb(scene));
        var image = read.Images.Single();
        Assert.Equal(("image/png", false), (image.MimeType, image.IsRaw));
        Assert.Equal(2, RenderedImage.Decode(image.Data.ToArray()).Width);
    }

    [Fact]
    public void FlatHeightsGiveTheNeutralNormal()
    {
        var map = NormalMaps.FromHeights(4, 4, new float[16], 5);
        Assert.Equal((ImagePixelFormat.Rgba8, 4, 4), (map.PixelFormat, map.Width, map.Height));
        for (var i = 0; i < 16; i++) Assert.Equal(new byte[] { 128, 128, 255, 255 }, map.Data.Slice(i * 4, 4).ToArray());
    }

    [Fact]
    public void SlopesTiltTheNormalAwayFromTheRise()
    {
        // Heights rise to the right (+X) and towards the top of the image (+Y of the normal map).
        var heights = new float[8 * 8];
        for (var y = 0; y < 8; y++) for (var x = 0; x < 8; x++) heights[y * 8 + x] = x * .1f - y * .05f;
        var map = NormalMaps.FromHeights(8, 8, heights, 2, wrap: false);
        var texel = map.Data.Slice((4 * 8 + 4) * 4, 4).Span;
        Assert.True(texel[0] < 128, $"red {texel[0]}");
        Assert.True(texel[1] < 128, $"green {texel[1]}");
        Assert.True(texel[2] > 200);
        // dx = 0.1 * 2, dy = 0.05 * 2: normal (-0.2, -0.1, 1) normalised.
        var n = System.Numerics.Vector3.Normalize(new(-.2f, -.1f, 1));
        Assert.Equal((int)MathF.Round((n.X * .5f + .5f) * 255), texel[0]);
        Assert.Equal((int)MathF.Round((n.Y * .5f + .5f) * 255), texel[1]);
        var fromImage = NormalMaps.FromHeightImage(Image.FromPixels(8, 8, heights.Select(h => (byte)Math.Clamp(h * 255 + 100, 0, 255)).ToArray(), ImagePixelFormat.R8), 2, wrap: false);
        Assert.True(fromImage.Data.Span[(4 * 8 + 4) * 4] < 128);
        Assert.Throws<ArgumentException>(() => NormalMaps.FromHeightImage(Image.FromRgba(1, 1, [0, 0, 0, 0])));
    }
}
