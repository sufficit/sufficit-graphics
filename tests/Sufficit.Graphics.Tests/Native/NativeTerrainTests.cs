using System.Numerics;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.Viewer;
using Sufficit.Graphics.WebGpu;
using Sufficit.Graphics.WebGpu.Native;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

/// <summary>
/// C30 on the GPU: the splat places the layers, one layer draws like the standard material with the same texture, height
/// blending lets the higher layer win, and the terrain demo compiles and draws in every scene module variant.
/// </summary>
[Trait(TestCategory.Name, TestCategory.Gpu)]
[Collection(GpuCollection.Name)]
public class NativeTerrainTests(ITestOutputHelper output)
{
    private const int Size = 96;

    private static TextureReference Solid(byte r, byte g, byte b, byte height = 255, int size = 4)
    {
        var rgba = new byte[size * size * 4];
        for (var i = 0; i < size * size; i++) (rgba[i * 4], rgba[i * 4 + 1], rgba[i * 4 + 2], rgba[i * 4 + 3]) = (r, g, b, height);
        return new TextureReference { Texture = new Texture { Image = Image.FromRgba(size, size, rgba) } };
    }

    private static TextureReference Noise(int size = 16)
    {
        var rgba = new byte[size * size * 4];
        var random = new Random(5);
        random.NextBytes(rgba);
        for (var i = 3; i < rgba.Length; i += 4) rgba[i] = 255;
        return new TextureReference { Texture = new Texture { Image = Image.FromRgba(size, size, rgba) } };
    }

    // A splat of size x size whose quadrants (u, v halves) each weigh one layer fully.
    private static TextureReference QuadrantSplat(int size = 8)
    {
        var rgba = new byte[size * size * 4];
        for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
                rgba[(y * size + x) * 4 + (x < size / 2 ? 0 : 1) + (y < size / 2 ? 0 : 2)] = 255;
        return new TextureReference
        {
            Texture = new Texture { Image = Image.FromRgba(size, size, rgba), Sampler = new Sampler { WrapS = TextureWrap.ClampToEdge, WrapT = TextureWrap.ClampToEdge } }
        };
    }

    // A 4 m ground quad seen from straight above, filling the frame, lit by an overhead sun with no environment.
    private static RenderedImage Draw(NativeRenderer renderer, Material material)
    {
        var scene = new Scene();
        scene.Add(new Node("ground") { Mesh = MeshBuilder.ToMesh("ground", MeshBuilder.Grid(4, 4, 4, material)) });
        renderer.Lighting.Environment = null;
        (renderer.Lighting.SunDirection, renderer.Lighting.Bloom, renderer.Lighting.AmbientOcclusion) = (-Vector3.UnitY, 0, 0);
        renderer.Load(scene, frameCamera: false);
        var camera = renderer.Camera;
        (camera.Target, camera.Radius, camera.Alpha, camera.Beta, camera.FieldOfView, camera.Near, camera.Far) =
            (Vector3.Zero, 4.4f, MathF.PI / 2, .0001f, 50 * MathF.PI / 180, .1f, 50);
        return renderer.Render(Size, Size);
    }

    private static Vector3 Pixel(RenderedImage image, int x, int y)
    {
        var i = (y * image.Width + x) * 4;
        return new Vector3(image.Rgba[i], image.Rgba[i + 1], image.Rgba[i + 2]);
    }

    [SkippableFact]
    public void TheSplatPlacesEachLayer()
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1 });
        var terrain = new TerrainLayers { Splat = QuadrantSplat() };
        foreach (var color in new[] { Solid(255, 0, 0), Solid(0, 255, 0), Solid(0, 0, 255), Solid(255, 255, 255) })
            terrain.Layers.Add(new TerrainLayer { BaseColor = color, Roughness = 1 });
        var image = Draw(renderer, new Material { Terrain = terrain });
        // TEXCOORD_0 of the grid runs along +X (u) and +Z (v); seen from above with the camera's up along -Z, v grows downwards.
        var (q0, q1, q2, q3) = (Pixel(image, 24, 24), Pixel(image, 72, 24), Pixel(image, 24, 72), Pixel(image, 72, 72));
        output.WriteLine($"quadrants {q0} {q1} {q2} {q3}");
        var corners = new[] { q0, q1, q2, q3 };
        var red = Array.FindIndex(corners, c => c.X > 2 * c.Y && c.X > 2 * c.Z);
        var green = Array.FindIndex(corners, c => c.Y > 2 * c.X && c.Y > 2 * c.Z);
        var blue = Array.FindIndex(corners, c => c.Z > 2 * c.X && c.Z > 2 * c.Y);
        var white = Array.FindIndex(corners, c => c.X > 100 && MathF.Abs(c.X - c.Z) < 20 && MathF.Abs(c.X - c.Y) < 20);
        Assert.True(red >= 0 && green >= 0 && blue >= 0 && white >= 0, $"{q0} {q1} {q2} {q3}");
        Assert.Equal(4, new[] { red, green, blue, white }.Distinct().Count());
        // Red and green share a v half, as do blue and white (splat rows), and red and blue share a u half.
        Assert.Equal(red / 2, green / 2);
        Assert.Equal(red % 2, blue % 2);
        Assert.Empty(NativeGpu.Problems(renderer));
    }

    [SkippableFact]
    public void OneLayerDrawsLikeTheStandardMaterial()
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1 });
        var texture = Noise();
        var terrain = new TerrainLayers();
        terrain.Layers.Add(new TerrainLayer { BaseColor = texture, Roughness = .55f, Metallic = 0, Scale = Vector2.One });
        var layered = Draw(renderer, new Material { Terrain = terrain });
        var standard = Draw(renderer, new Material { BaseColorTexture = texture, RoughnessFactor = .55f, MetallicFactor = 0 });
        var comparison = layered.Compare(standard);
        output.WriteLine($"one layer against the standard material: mean {comparison.MeanDifference:0.000}, {comparison.OffShare:P2} off");
        Assert.True(comparison.MeanDifference < .5, $"mean {comparison.MeanDifference}");
        Assert.Empty(NativeGpu.Problems(renderer));
    }

    [SkippableFact]
    public void SharpeningRaisesTheContrastOfDetailAndLeavesFlatGroundAlone()
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1 });
        // Neighbouring pixels of the middle of the frame, away from the edge of the ground.
        static double Contrast(RenderedImage image)
        {
            double sum = 0;
            for (var y = 24; y < 72; y++)
                for (var x = 24; x < 72; x++) sum += Vector3.Distance(Pixel(image, x, y), Pixel(image, x + 1, y));
            return sum / (48 * 48);
        }
        (RenderedImage Soft, RenderedImage Sharp) Pair(TextureReference texture)
        {
            var material = new Material { BaseColorTexture = texture, RoughnessFactor = 1, MetallicFactor = 0 };
            renderer.Lighting.Sharpness = 0;
            var soft = Draw(renderer, material);
            renderer.Lighting.Sharpness = 1;
            return (soft, Draw(renderer, material));
        }

        var detail = Pair(Noise());
        output.WriteLine($"contrast {Contrast(detail.Soft):0.00} -> {Contrast(detail.Sharp):0.00}");
        Assert.True(Contrast(detail.Sharp) > Contrast(detail.Soft) * 1.1);
        // The background counts as the pixel itself, so the edge of the ground gets no halo either.
        var flat = Pair(Solid(120, 120, 120)).Soft.Compare(Pair(Solid(120, 120, 120)).Sharp);
        Assert.True(flat.MeanDifference < .5, $"mean {flat.MeanDifference}");
        Assert.Empty(NativeGpu.Problems(renderer));
    }

    [SkippableFact]
    public void DepthOfFieldBlursOnlyWhatIsOutOfFocus()
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1 });
        static double Contrast(RenderedImage image)
        {
            double sum = 0;
            for (var y = 24; y < 72; y++)
                for (var x = 24; x < 72; x++) sum += Vector3.Distance(Pixel(image, x, y), Pixel(image, x + 1, y));
            return sum / (48 * 48);
        }
        // One texel of noise is about one pixel; the ground lies 4.4 m from the camera, at its target.
        var material = new Material { BaseColorTexture = Noise(96), RoughnessFactor = 1, MetallicFactor = 0 };
        var off = Draw(renderer, material);
        renderer.Lighting.DepthOfField = 1;
        var focused = Draw(renderer, material);
        renderer.Lighting.FocusDistance = 1;
        var blurred = Draw(renderer, material);

        output.WriteLine($"contrast {Contrast(off):0.00}, in focus {Contrast(focused):0.00}, out of focus {Contrast(blurred):0.00}");
        Assert.True(off.Compare(focused).MeanDifference < .5);
        Assert.True(Contrast(blurred) < Contrast(off) * .85);
        Assert.Empty(NativeGpu.Problems(renderer));
    }

    [SkippableFact]
    public void ADetailLayerMultipliesTheGroundInsteadOfCoveringIt()
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1 });
        RenderedImage Ground(Vector3 colour, byte strength, bool layered)
        {
            var terrain = new TerrainLayers { Splat = layered ? Solid(255, strength, 0, 0) : null };
            terrain.Layers.Add(new TerrainLayer { BaseColor = Solid(200, 120, 60), Color = colour, Roughness = 1 });
            if (layered) terrain.Layers.Add(new TerrainLayer { BaseColor = Solid(255, 255, 255), Color = new Vector3(.5f), Roughness = .1f, Detail = true });
            return Draw(renderer, new Material { Terrain = terrain });
        }

        // Full strength halves the ground's colour and keeps its hue and roughness; no strength leaves it alone.
        var full = Ground(Vector3.One, 255, true).Compare(Ground(new Vector3(.5f), 0, false));
        var none = Ground(Vector3.One, 0, true).Compare(Ground(Vector3.One, 0, false));
        output.WriteLine($"detail: full {full.MeanDifference:0.000}, none {none.MeanDifference:0.000}");
        Assert.True(full.MeanDifference < .5 && none.MeanDifference < .5, $"{full.MeanDifference} {none.MeanDifference}");
        Assert.Empty(NativeGpu.Problems(renderer));
    }

    [SkippableFact]
    public void HeightBlendingLetsTheHigherLayerWin()
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1 });
        // Equal weights everywhere; the green layer stands higher.
        var even = Solid(128, 128, 0, size: 8);
        RenderedImage With(float blend)
        {
            var terrain = new TerrainLayers { Splat = even, HeightBlend = blend };
            terrain.Layers.Add(new TerrainLayer { BaseColor = Solid(255, 0, 0, height: 64), Roughness = 1 });
            terrain.Layers.Add(new TerrainLayer { BaseColor = Solid(0, 255, 0, height: 200), Roughness = 1 });
            return Draw(renderer, new Material { Terrain = terrain });
        }
        var (linear, height) = (Pixel(With(0), 48, 48), Pixel(With(.2f), 48, 48));
        output.WriteLine($"linear {linear}, height blend {height}");
        Assert.InRange(linear.X / Math.Max(linear.Y, 1), .7f, 1.4f);
        Assert.True(height.Y > 2.5f * height.X && linear.Y < 1.2f * linear.X, $"{linear} -> {height}");
        Assert.Empty(NativeGpu.Problems(renderer));
    }

    [SkippableTheory]
    [InlineData(16, false)]
    [InlineData(4, false)]
    [InlineData(16, true)]
    public void TheTerrainDemoDrawsInEveryModuleVariant(int taps, bool half)
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { LocalShadowTaps = taps, HalfPrecision = half });
        Skip.If(half && !renderer.HalfPrecision, $"{renderer.Adapter} has no shader-f16.");
        renderer.Lighting.Sky = Sky.Morning();
        renderer.Load(TerrainDemo.Create(), frameCamera: true);
        var image = renderer.Render(160, 120);
        var ground = Pixel(image, 80, 90);
        output.WriteLine($"taps {taps}, f16 {half}: ground {ground}");
        Assert.True(ground.X + ground.Y + ground.Z > 30, "lit ground");
        Assert.Empty(NativeGpu.Problems(renderer));
    }
}
