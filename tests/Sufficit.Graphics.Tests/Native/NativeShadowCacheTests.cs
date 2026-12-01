using System.Numerics;
using Sufficit.Graphics.WebGpu;
using Sufficit.Graphics.WebGpu.Native;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

/// <summary>
/// C25 on the GPU: with shadow map caching every frame of a sequence (static frames, a moving caster, a moving spot light,
/// a moving point light, a moving camera) is byte for byte the image drawn without it, while the static frames submit no
/// shadow pass.
/// </summary>
[Trait(TestCategory.Name, TestCategory.Gpu)]
[Collection(GpuCollection.Name)]
public class NativeShadowCacheTests(ITestOutputHelper output)
{
    // What changes before each frame; the counts expect the scene of TestScenes.Everything without water and rain.
    private static readonly string[] Steps = ["first", "still", "still", "crate", "still", "lamp", "globe", "camera", "still"];

    private (RenderedImage Image, ShadowPassCounts Passes)[] Run(bool caching)
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1, ShadowMapSize = 1024 });
        var scene = TestScenes.Everything();
        scene.Water.Clear();
        scene.Weather.Rain = 0;
        renderer.Load(scene);
        (renderer.Camera.Radius, renderer.Camera.Beta) = (9, 1.15f);
        renderer.Lighting.ShadowMapCaching = caching;
        var frames = new List<(RenderedImage, ShadowPassCounts)>();
        foreach (var step in Steps)
        {
            switch (step)
            {
                case "crate": scene.Nodes.First(n => n.Name == "crate").Translation += new Vector3(.25f, 0, .1f); break;
                case "lamp": scene.Nodes.First(n => n.Name == "lamp").Translation += new Vector3(.3f, 0, 0); break;
                case "globe": scene.Nodes.First(n => n.Name == "globe").Translation += new Vector3(.2f, .1f, 0); break;
                case "camera": renderer.Camera.Alpha += .2f; break;
            }
            frames.Add((renderer.Render(160, 120, 0), renderer.ShadowPasses));
        }
        Assert.Empty(renderer.Diagnostics);
        return [.. frames];
    }

    [SkippableFact]
    public void CachedShadowMapsDrawTheSameImagesAsFreshOnes()
    {
        var cached = Run(caching: true);
        var fresh = Run(caching: false);
        for (var i = 0; i < Steps.Length; i++)
        {
            output.WriteLine($"{i} {Steps[i]}: cached {cached[i].Passes}, uncached {fresh[i].Passes}, {cached[i].Image.Compare(fresh[i].Image)}");
            Assert.Equal(fresh[i].Image.Rgba, cached[i].Image.Rgba);
            Assert.Equal(0, fresh[i].Passes.Cached);
            Assert.Equal(fresh[i].Passes.Total, cached[i].Passes.Total);
        }
        var total = fresh[0].Passes.Total;
        Assert.Equal(3 + 1 + 6, total);
        Assert.Equal(new ShadowPassCounts(total, 0), cached[0].Passes);
        // Static frames submit nothing; a change redraws only some maps.
        for (var i = 1; i < Steps.Length; i++)
            if (Steps[i] == "still") Assert.Equal(new ShadowPassCounts(0, total), cached[i].Passes);
            else Assert.InRange(cached[i].Passes.Rendered, 1, total - 1);
        // The moved spot light draws only its own map.
        Assert.Equal(1, cached[Array.IndexOf(Steps, "lamp")].Passes.Rendered);
        // The sanity check that the sequence moves something visible.
        Assert.True(cached[0].Image.Compare(cached[3].Image).MeanDifference > 0);
    }
}
