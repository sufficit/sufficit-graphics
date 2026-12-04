using System.Numerics;
using System.Runtime.InteropServices;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.WebGpu;
using Sufficit.Graphics.WebGpu.Native;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

/// <summary>
/// C34 on the GPU: raw images draw exactly like the same texels encoded as PNG, update in place, and replay from captures;
/// the new primitives draw normal-mapped with a map built from heights.
/// </summary>
[Trait(TestCategory.Name, TestCategory.Gpu)]
[Collection(GpuCollection.Name)]
public class NativeRawTextureTests(ITestOutputHelper output)
{
    private const int Size = 64;

    private static byte[] Noise(int size, int seed)
    {
        var rgba = new byte[size * size * 4];
        new Random(seed).NextBytes(rgba);
        for (var i = 3; i < rgba.Length; i += 4) rgba[i] = 255;
        return rgba;
    }

    private static TextureReference Reference(Image image) => new() { Texture = new Texture { Image = image } };

    // A ground quad seen from straight above, filling the frame, lit by an overhead sun without an environment.
    private static byte[] Draw(NativeRenderer renderer, Material material)
    {
        var scene = new Scene();
        scene.Add(new Node("ground") { Mesh = MeshBuilder.ToMesh("ground", MeshBuilder.Grid(4, 4, 4, material)) });
        Setup(renderer);
        renderer.Load(scene, frameCamera: false);
        return renderer.Render(Size, Size).Rgba;
    }

    private static void Setup(NativeRenderer renderer)
    {
        renderer.Lighting.Environment = null;
        (renderer.Lighting.SunDirection, renderer.Lighting.Bloom, renderer.Lighting.AmbientOcclusion) = (Vector3.Normalize(new Vector3(.3f, -1, .2f)), 0, 0);
        var camera = renderer.Camera;
        (camera.Target, camera.Radius, camera.Alpha, camera.Beta, camera.FieldOfView, camera.Near, camera.Far) =
            (Vector3.Zero, 4.4f, MathF.PI / 2, .0001f, 50 * MathF.PI / 180, .1f, 50);
    }

    [SkippableFact]
    public void RawTexelsDrawByteForByteLikeTheirPng()
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1 });
        var (albedo, normals) = (Noise(16, 1), Noise(16, 2));
        var encoded = Draw(renderer, new Material
        {
            BaseColorTexture = Reference(Image.FromRgba(16, 16, albedo)), NormalTexture = Reference(Image.FromRgba(16, 16, normals)),
        });
        var raw = Draw(renderer, new Material
        {
            BaseColorTexture = Reference(Image.FromPixels(16, 16, albedo)), NormalTexture = Reference(Image.FromPixels(16, 16, normals)),
        });
        Assert.Equal(encoded, raw);
        Assert.Empty(NativeGpu.Problems(renderer));
    }

    [SkippableFact]
    public void EditedPixelsUpdateTheTextureInPlace()
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1 });
        var (first, second) = (Noise(32, 3), Noise(32, 4));
        var expected = Draw(renderer, new Material { BaseColorTexture = Reference(Image.FromRgba(32, 32, second)) });
        var image = Image.FromPixels(32, 32, first);
        var before = Draw(renderer, new Material { BaseColorTexture = Reference(image) });
        Assert.NotEqual(expected, before);
        var bytes = renderer.Memory.Textures;
        image.SetPixels(second);
        var after = renderer.Render(Size, Size).Rgba;
        Assert.Equal(expected, after);
        Assert.Equal(bytes, renderer.Memory.Textures);
        Assert.Empty(NativeGpu.Problems(renderer));
    }

    [SkippableFact]
    public void AddingAndRemovingACoreMapChangesThePipelineOfALiveMaterial()
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1 });
        var texture = Reference(Image.FromPixels(16, 16, Noise(16, 17)));
        var expected = Draw(renderer, new Material { BaseColorTexture = texture });
        var material = new Material();
        var untextured = Draw(renderer, material);
        Assert.NotEqual(expected, untextured);

        material.BaseColorTexture = texture;
        Assert.Equal(expected, renderer.Render(Size, Size).Rgba);
        material.BaseColorTexture = null;
        Assert.Equal(untextured, renderer.Render(Size, Size).Rgba);
        Assert.Empty(NativeGpu.Problems(renderer));
    }

    [SkippableFact]
    public void CapturesReplayTheUpdates()
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1 });
        var image = Image.FromPixels(32, 32, Noise(32, 5));
        Draw(renderer, new Material { BaseColorTexture = Reference(image) });
        var capture = renderer.CaptureAsync();
        image.SetPixels(Noise(32, 6));
        var drawn = renderer.Render(Size, Size).Rgba;
        Assert.Equal(drawn, renderer.Replay(capture.Result).Rgba);
    }

    [SkippableFact]
    public void HalfFloatAndSingleChannelImagesDrawTheirValues()
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1 });
        // Linear 0.2 grey: as half floats, and as the sRGB-encoded 8-bit value the base colour slot decodes to the same.
        var encoded = (byte)MathF.Round(SrgbEncode(.2f) * 255);
        var rgba = new byte[4 * 4 * 4];
        for (var i = 0; i < 16; i++) (rgba[i * 4], rgba[i * 4 + 1], rgba[i * 4 + 2], rgba[i * 4 + 3]) = (encoded, encoded, encoded, 255);
        var reference = Draw(renderer, new Material { BaseColorTexture = Reference(Image.FromPixels(4, 4, rgba)) });
        var halves = Enumerable.Repeat((Half).2f, 4 * 4 * 4).ToArray();
        for (var i = 3; i < halves.Length; i += 4) halves[i] = (Half)1;
        var hdr = Draw(renderer, new Material { BaseColorTexture = Reference(Image.FromPixels(4, 4, MemoryMarshal.AsBytes(halves.AsSpan()), ImagePixelFormat.Rgba16Float)) });
        output.WriteLine($"8-bit {reference[(32 * Size + 32) * 4]}, half {hdr[(32 * Size + 32) * 4]}");
        Assert.InRange(MeanDifference(reference, hdr), 0, 1.5);
        // R8 is linear and reads (r, 0, 0, 1): 51 is linear 0.2 red, like an sRGB-encoded RGBA8 texel of the same value.
        var red = Draw(renderer, new Material { BaseColorTexture = Reference(Image.FromPixels(4, 4, Enumerable.Repeat((byte)51, 16).ToArray(), ImagePixelFormat.R8)) });
        var redReference = new byte[16 * 4];
        for (var i = 0; i < 16; i++) (redReference[i * 4], redReference[i * 4 + 3]) = (encoded, 255);
        var expected = Draw(renderer, new Material { BaseColorTexture = Reference(Image.FromPixels(4, 4, redReference)) });
        Assert.InRange(MeanDifference(expected, red), 0, 1.5);
        Assert.Empty(NativeGpu.Problems(renderer));
    }

    [SkippableFact]
    public void PrimitivesDrawWithANormalMapFromHeights()
    {
        using var renderer = NativeGpu.Create(output);
        var heights = new float[32 * 32];
        for (var i = 0; i < heights.Length; i++) heights[i] = MathF.Sin(i % 32 * .6f) * MathF.Cos(i / 32 * .6f);
        var material = new Material { BaseColorFactor = new Vector4(.8f, .6f, .4f, 1), NormalTexture = Reference(NormalMaps.FromHeights(32, 32, heights, 2)) };
        var scene = new Scene();
        var shapes = new[]
        {
            MeshBuilder.Icosphere(.5f, 3, material), MeshBuilder.Cylinder(.4f, 1, 24, material: material), MeshBuilder.Cone(.4f, 1, 24, material: material),
            MeshBuilder.Torus(.4f, .12f, material: material), MeshBuilder.Capsule(.25f, 1, MeshPivot.Center, material: material),
        };
        for (var i = 0; i < shapes.Length; i++)
            scene.Add(new Node($"shape {i}") { Mesh = MeshBuilder.ToMesh($"shape {i}", shapes[i]), Translation = new Vector3(i * 1.2f - 2.4f, 0, 0) });
        renderer.Load(scene);
        var image = renderer.Render(160, 64);
        Assert.Empty(NativeGpu.Problems(renderer));
        var background = renderer.Lighting.Background * 255;
        var drawn = 0;
        for (var i = 0; i < image.Rgba.Length; i += 4)
            if (MathF.Abs(image.Rgba[i] - background.X) + MathF.Abs(image.Rgba[i + 1] - background.Y) + MathF.Abs(image.Rgba[i + 2] - background.Z) > 30) drawn++;
        output.WriteLine($"{drawn} of {160 * 64} pixels drawn");
        Assert.InRange(drawn, 160 * 64 / 10, 160 * 64);
    }

    private static float SrgbEncode(float c) => c <= .0031308f ? c * 12.92f : 1.055f * MathF.Pow(c, 1 / 2.4f) - .055f;

    private static double MeanDifference(byte[] a, byte[] b)
    {
        double total = 0;
        for (var i = 0; i < a.Length; i += 4) total += (Math.Abs(a[i] - b[i]) + Math.Abs(a[i + 1] - b[i + 1]) + Math.Abs(a[i + 2] - b[i + 2])) / 3.0;
        return total / (a.Length / 4);
    }
}
