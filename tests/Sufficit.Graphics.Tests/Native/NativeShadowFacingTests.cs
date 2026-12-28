using System.Numerics;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.WebGpu;
using Sufficit.Graphics.WebGpu.Native;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

// Lights that cannot reach a surface skip their shadow lookup: the image must stay the same.
[Trait(TestCategory.Name, TestCategory.Gpu)]
[Collection(GpuCollection.Name)]
public class NativeShadowFacingTests(ITestOutputHelper output)
{
    [SkippableFact]
    public void SkippingLightsBehindTheSurfaceKeepsTheImage()
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1, ShadowMapSize = 512 });
        // Sun, spot and point lights with shadows, plus the two materials that take light the base normal does not face.
        var scene = TestScenes.Everything();
        var coated = new Material { Name = "coated", ClearcoatFactor = 1, ClearcoatRoughnessFactor = .2f };
        var leaf = new Material { Name = "leaf", DiffuseTransmissionFactor = .8f, DiffuseTransmissionColorFactor = new(.4f, 1, .2f) };
        scene.Add(TestScenes.Ball("coated", new Vector3(3.5f, 1, 1), coated));
        scene.Add(TestScenes.Ball("leaf", new Vector3(-3.5f, 1, 1), leaf));
        renderer.Lighting.Shadows = true;
        renderer.Load(scene);
        (renderer.Camera.Radius, renderer.Camera.Beta) = (12, 1.2f);
        var skipping = renderer.Render(192, 128, 0);

        var module = WgslSources.Get("scene", 1);
        const string test = "return translucent || dot(s.n, l) > 0.0";
        Assert.Contains(test, module, StringComparison.Ordinal);
        renderer.ReloadShaders(new Dictionary<string, string>
            { ["scene"] = module.Replace(test, "return true || dot(s.n, l) > 0.0", StringComparison.Ordinal) });
        var everyLight = renderer.Render(192, 128, 0);
        var difference = skipping.Compare(everyLight, threshold: 2);
        output.WriteLine(difference.ToString());
        Assert.True(difference.MeanDifference < .02 && difference.OffShare == 0, difference.ToString());

        // The lights must matter here, or the comparison would prove nothing.
        renderer.ReloadShaders(new Dictionary<string, string>
            { ["scene"] = module.Replace(test, "return dot(s.n, l) > 2.0", StringComparison.Ordinal) });
        Assert.True(everyLight.Compare(renderer.Render(192, 128, 0)).MeanDifference > 1);
        Assert.Empty(NativeGpu.Problems(renderer));
    }
}
