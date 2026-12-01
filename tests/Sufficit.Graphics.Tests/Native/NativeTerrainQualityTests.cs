using System.Numerics;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.Viewer;
using Sufficit.Graphics.WebGpu;
using Sufficit.Graphics.WebGpu.Native;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

/// <summary>
/// C31 on the GPU: a terrain quality level draws exactly what the full level draws for a terrain without the parts it
/// removes (medium: no normal maps; low: no height blend either), and the demo draws at every level.
/// </summary>
[Trait(TestCategory.Name, TestCategory.Gpu)]
[Collection(GpuCollection.Name)]
public class NativeTerrainQualityTests(ITestOutputHelper output)
{
    private const int Size = 96;

    private static TextureReference Texture(Func<int, int, (byte, byte, byte, byte)> texel, int size = 8)
    {
        var rgba = new byte[size * size * 4];
        for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
                (rgba[(y * size + x) * 4], rgba[(y * size + x) * 4 + 1], rgba[(y * size + x) * 4 + 2], rgba[(y * size + x) * 4 + 3]) = texel(x, y);
        return new TextureReference { Texture = new Texture { Image = Image.FromRgba(size, size, rgba) } };
    }

    // Two layers mixed evenly, the second one higher; tilted normal maps with a roughness multiplier in alpha.
    private static Material Ground(bool normals, float heightBlend)
    {
        var terrain = new TerrainLayers { Splat = Texture((_, _) => (128, 128, 0, 0)), HeightBlend = heightBlend };
        terrain.Layers.Add(new TerrainLayer
        {
            BaseColor = Texture((_, _) => (230, 60, 40, 64)), Roughness = .6f,
            Normal = normals ? Texture((x, _) => ((byte)(x % 2 == 0 ? 40 : 215), 128, 200, 128)) : null
        });
        terrain.Layers.Add(new TerrainLayer
        {
            BaseColor = Texture((_, _) => (40, 200, 60, 200)), Roughness = .8f,
            Normal = normals ? Texture((_, y) => (128, (byte)(y % 2 == 0 ? 40 : 215), 200, 255)) : null
        });
        return new Material { Terrain = terrain };
    }

    // A 4 m ground quad seen from above under a slanted sun (so tilted normals change the shading).
    private static RenderedImage Draw(NativeRenderer renderer, Material material)
    {
        var scene = new Scene();
        scene.Add(new Node("ground") { Mesh = MeshBuilder.ToMesh("ground", MeshBuilder.Grid(4, 4, 4, material)) });
        renderer.Lighting.Environment = null;
        (renderer.Lighting.SunDirection, renderer.Lighting.Bloom, renderer.Lighting.AmbientOcclusion) = (new Vector3(-.6f, -1, -.3f), 0, 0);
        renderer.Load(scene, frameCamera: false);
        var camera = renderer.Camera;
        (camera.Target, camera.Radius, camera.Alpha, camera.Beta, camera.FieldOfView, camera.Near, camera.Far) =
            (Vector3.Zero, 4.4f, MathF.PI / 2, .0001f, 50 * MathF.PI / 180, .1f, 50);
        return renderer.Render(Size, Size);
    }

    [SkippableFact]
    public void EachLevelDrawsTheFullTerrainWithoutThePartsItRemoves()
    {
        using var high = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1 });
        using var medium = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1, TerrainQuality = TerrainQuality.Medium });
        using var low = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1, TerrainQuality = TerrainQuality.Low });
        Assert.Equal([TerrainQuality.High, TerrainQuality.Medium, TerrainQuality.Low], [high.Quality.TerrainQuality, medium.Quality.TerrainQuality, low.Quality.TerrainQuality]);
        var full = Draw(high, Ground(normals: true, heightBlend: .2f));
        var fullTextures = high.Memory.Textures;
        var flat = Draw(high, Ground(normals: false, heightBlend: .2f));
        var linear = Draw(high, Ground(normals: false, heightBlend: 0));
        var atMedium = Draw(medium, Ground(normals: true, heightBlend: .2f));
        var mediumTextures = medium.Memory.Textures;
        var atLow = Draw(low, Ground(normals: true, heightBlend: .2f));
        var (normalMaps, heightBlend) = (full.Compare(flat), flat.Compare(linear));
        var (mediumAgainstFlat, lowAgainstLinear) = (atMedium.Compare(flat), atLow.Compare(linear));
        output.WriteLine($"normal maps change {normalMaps.MeanDifference:0.00} levels, height blending {heightBlend.MeanDifference:0.00}; "
            + $"medium against no normal maps {mediumAgainstFlat.MeanDifference:0.0000}, low against no height blend {lowAgainstLinear.MeanDifference:0.0000}");
        // The parts are visible in this scene, and each level is the full shader without them, byte for byte.
        Assert.True(normalMaps.MeanDifference > 2 && heightBlend.MeanDifference > 2, $"{normalMaps.MeanDifference} {heightBlend.MeanDifference}");
        Assert.Equal(flat.Rgba, atMedium.Rgba);
        Assert.Equal(linear.Rgba, atLow.Rgba);
        // Fewer textures: two base colours and the splat instead of five maps.
        Assert.True(mediumTextures < fullTextures, $"{mediumTextures} against {fullTextures}");
        foreach (var renderer in new[] { high, medium, low }) Assert.Empty(NativeGpu.Problems(renderer));
    }

    [SkippableTheory]
    [InlineData(TerrainQuality.Medium)]
    [InlineData(TerrainQuality.Low)]
    public void TheTerrainDemoDrawsAtReducedLevels(TerrainQuality quality)
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { TerrainQuality = quality, LocalShadowTaps = 4 });
        renderer.Lighting.Sky = Sky.Morning();
        renderer.Load(TerrainDemo.Create(), frameCamera: true);
        var image = renderer.Render(160, 120);
        var i = (90 * image.Width + 80) * 4;
        output.WriteLine($"{quality}: ground {image.Rgba[i]}, {image.Rgba[i + 1]}, {image.Rgba[i + 2]}");
        Assert.True(image.Rgba[i] + image.Rgba[i + 1] + image.Rgba[i + 2] > 30, "lit ground");
        Assert.Empty(NativeGpu.Problems(renderer));
    }
}
