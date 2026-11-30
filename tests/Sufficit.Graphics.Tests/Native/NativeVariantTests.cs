using Sufficit.Graphics.Formats.Gltf;
using Sufficit.Graphics.WebGpu.Native;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

/// <summary>Material variants through the native executor: switching recolours the model without validation errors.</summary>
[Trait(TestCategory.Name, TestCategory.Gpu)]
[Collection(GpuCollection.Name)]
public class NativeVariantTests(ITestOutputHelper output)
{
    [SkippableFact]
    public void SwitchingVariantsRecoloursTheModel()
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { Ground = false });
        var (scene, _, _, _) = MaterialVariantTests.Product();
        renderer.Load(scene);
        renderer.Lighting.Environment = null;
        (byte R, byte G, byte B) Centre()
        {
            var image = renderer.Render(64, 64);
            var at = (32 * 64 + 32) * 4;
            return (image.Rgba[at], image.Rgba[at + 1], image.Rgba[at + 2]);
        }
        var red = Centre();
        scene.SelectVariant("green");
        var green = Centre();
        scene.SelectVariant("blue");
        var blue = Centre();
        scene.ResetVariant();
        var back = Centre();
        output.WriteLine($"red {red}, green {green}, blue {blue}, back {back}");
        Assert.Empty(renderer.Messages);
        Assert.True(red.R > 2 * red.G && red.R > 2 * red.B, $"{red}");
        Assert.True(green.G > 2 * green.R && green.G > 2 * green.B, $"{green}");
        Assert.True(blue.B > 2 * blue.R && blue.B > 2 * blue.G, $"{blue}");
        Assert.Equal(red, back);
    }

    [SkippableFact]
    [Trait(TestCategory.Name, TestCategory.Samples)]
    public void EveryShoeVariantRendersDifferently()
    {
        var path = SampleAssets.Require("khronos", "MaterialsVariantsShoe", "glTF-Binary", "MaterialsVariantsShoe.glb");
        using var renderer = NativeGpu.Create(output);
        var scene = GltfReader.Load(path);
        renderer.Load(scene);
        var images = new List<RenderedImage>();
        for (var v = 0; v < scene.MaterialVariants.Count; v++)
        {
            scene.SelectVariant(v);
            images.Add(renderer.Render(96, 96));
        }
        Assert.Empty(NativeGpu.Problems(renderer));
        for (var a = 0; a < images.Count; a++)
            for (var b = a + 1; b < images.Count; b++)
            {
                var difference = images[a].Compare(images[b]).MeanDifference;
                output.WriteLine($"{scene.MaterialVariants[a]} vs {scene.MaterialVariants[b]}: {difference:0.00}");
                Assert.True(difference > 1, $"{scene.MaterialVariants[a]} and {scene.MaterialVariants[b]} look alike ({difference:0.00})");
            }
        // The first variant is the asset's default look.
        scene.ResetVariant();
        Assert.Equal(0, renderer.Render(96, 96).Compare(images[0]).MeanDifference, 1);
    }
}
