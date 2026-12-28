using System.Numerics;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.WebGpu;
using Sufficit.Graphics.WebGpu.Native;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

[Trait(TestCategory.Name, TestCategory.Gpu)]
[Collection(GpuCollection.Name)]
public class NativeTerrainSparseTests(ITestOutputHelper output)
{
    private const string Skip = "if (weight > 0.0) { texel = textureSampleGrad(map, samp, uv, dx, dy); }";

    private static TextureReference Noise(int seed, int size = 64)
    {
        var rgba = new byte[size * size * 4];
        new Random(seed).NextBytes(rgba);
        for (var i = 3; i < rgba.Length; i += 4) rgba[i] = 255;
        return new TextureReference { Texture = new Texture { Image = Image.FromRgba(size, size, rgba) } };
    }

    // Four columns of one layer each; the filter between texels mixes two layers at every border.
    private static TextureReference Columns()
    {
        const int size = 8;
        var rgba = new byte[size * size * 4];
        for (var i = 0; i < size * size; i++) rgba[i * 4 + i % size / 2] = 255;
        var sampler = new Sampler { WrapS = TextureWrap.ClampToEdge, WrapT = TextureWrap.ClampToEdge };
        return new TextureReference { Texture = new Texture { Image = Image.FromRgba(size, size, rgba), Sampler = sampler } };
    }

    // Layers without weight are not read; the picture must be the one that reads all four everywhere.
    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void SkippingWeightlessLayersKeepsTheImage(bool detail)
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1 });
        var terrain = new TerrainLayers { Splat = Columns() };
        for (var i = 0; i < 4; i++)
            terrain.Layers.Add(new TerrainLayer { BaseColor = Noise(i + 1), Roughness = 1, Scale = new Vector2(3 + i), Detail = detail && i == 1 });
        var scene = new Scene();
        scene.Add(new Node("ground") { Mesh = MeshBuilder.ToMesh("ground", MeshBuilder.Grid(12, 12, 4, new Material { Terrain = terrain })) });
        renderer.Lighting.Environment = null;
        (renderer.Lighting.SunDirection, renderer.Lighting.Bloom, renderer.Lighting.AmbientOcclusion) = (-Vector3.UnitY, 0, 0);
        renderer.Load(scene, frameCamera: false);
        // A low camera, so the ground spans several mip levels.
        var camera = renderer.Camera;
        (camera.Target, camera.Radius, camera.Alpha, camera.Beta, camera.FieldOfView, camera.Near, camera.Far) =
            (Vector3.Zero, 7, MathF.PI / 2, 1.2f, 50 * MathF.PI / 180, .1f, 50);
        var sparse = renderer.Render(192, 128);

        var module = WgslSources.Get("scene", 1);
        Assert.Contains(Skip, module, StringComparison.Ordinal);
        RenderedImage With(string line)
        {
            renderer.ReloadShaders(new Dictionary<string, string> { ["scene"] = module.Replace(Skip, line, StringComparison.Ordinal) });
            return renderer.Render(192, 128);
        }
        var full = With("texel = textureSample(map, samp, uv);");
        var difference = sparse.Compare(full, threshold: 4);
        output.WriteLine(difference.ToString());
        Assert.True(difference.MeanDifference < .1 && difference.OffShare < .005, difference.ToString());

        // The layers must be visible, or the comparison would prove nothing.
        Assert.True(full.Compare(With("texel = vec4f(1.0);")).MeanDifference > 1);
        Assert.Empty(NativeGpu.Problems(renderer));
    }
}
