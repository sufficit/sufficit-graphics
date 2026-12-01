using System.Numerics;
using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.WebGpu;
using Sufficit.Graphics.WebGpu.Native;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

/// <summary>
/// C32 on the GPU: with far cascades redrawn every few frames the image stays close to the exact one in every frame of a
/// sequence with a moving caster and an orbiting camera, the shadow next to the camera is the exact one, and a light held
/// within its step draws no shadow pass until it has turned past it.
/// </summary>
[Trait(TestCategory.Name, TestCategory.Gpu)]
[Collection(GpuCollection.Name)]
public class NativeShadowUpdateTests(ITestOutputHelper output)
{
    // A ground with a walker close to the camera and columns out to 60 m, so every cascade holds casters.
    private static (Scene Scene, Node Walker) Yard()
    {
        var scene = new Scene();
        var walker = scene.Add(new Node("walker") { Translation = new(0, .9f, 2), Mesh = MeshBuilder.ToMesh("walker", MeshBuilder.Box(new Vector3(.5f, 1.8f, .5f))) });
        for (var i = 0; i < 10; i++)
            scene.Add(new Node($"column{i}") { Translation = new(i % 2 == 0 ? -3 : 3, 1.5f, -4 - i * 6), Mesh = MeshBuilder.ToMesh("column", MeshBuilder.Box(new Vector3(.8f, 3, .8f))) });
        return (scene, walker);
    }

    private (RenderedImage Image, ShadowPassCounts Passes)[] Run(int interval)
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1, ShadowMapSize = 1024, ShadowCascadeInterval = interval });
        var (scene, walker) = Yard();
        renderer.Load(scene, frameCamera: false);
        renderer.Lighting.Environment = null;
        (renderer.Lighting.Bloom, renderer.Lighting.AmbientOcclusion) = (0, 0);
        var camera = renderer.Camera;
        (camera.Target, camera.Radius, camera.Alpha, camera.Beta, camera.Far) = (new Vector3(0, 1, 0), 9, MathF.PI / 2, 1.25f, 200);
        var frames = new List<(RenderedImage, ShadowPassCounts)>();
        for (var f = 0; f < 10; f++)
        {
            walker.Translation += new Vector3(.12f, 0, 0);
            camera.Alpha += .004f;
            frames.Add((renderer.Render(192, 128, 0), renderer.ShadowPasses));
        }
        Assert.Empty(NativeGpu.Problems(renderer));
        return [.. frames];
    }

    [SkippableFact]
    public void CascadesRedrawnEveryFewFramesStayCloseToTheExactImage()
    {
        var (exact, spread) = (Run(1), Run(2));
        var (drawnExact, drawnSpread) = (0, 0);
        for (var f = 0; f < exact.Length; f++)
        {
            var comparison = spread[f].Image.Compare(exact[f].Image);
            output.WriteLine($"{f}: exact {exact[f].Passes}, every few frames {spread[f].Passes}, {comparison}");
            (drawnExact, drawnSpread) = (drawnExact + exact[f].Passes.Rendered, drawnSpread + spread[f].Passes.Rendered);
            // The walker's shadow is in the first cascade, which is always current; the far cascades are fitted 12.5%
            // larger and up to three frames old, which moves shadow edges of far columns by a fraction of a texel.
            Assert.True(comparison.MeanDifference < .5 && comparison.OffShare < .01, $"frame {f}: {comparison}");
            // The first frame draws every cascade; afterwards the first one and at most one far cascade.
            Assert.InRange(spread[f].Passes.Rendered, 1, f == 0 ? 3 : 2);
        }
        // The orbiting camera redraws three cascades per frame; with turns, the first every frame, the second every other
        // frame and the third every fourth.
        Assert.Equal(3 * exact.Length, drawnExact);
        Assert.InRange(drawnSpread, exact.Length + 5, exact.Length + 10);
        Assert.True(spread[^1].Image.Compare(spread[0].Image).MeanDifference > .5, "the sequence moves something visible");
    }

    [SkippableFact]
    public void ALightHeldWithinItsStepDrawsNoShadowPass()
    {
        using var held = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1, ShadowMapSize = 1024, ShadowLightStep = .5f });
        using var exact = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1, ShadowMapSize = 1024 });
        (RenderedImage Image, int Drawn) Draw(NativeRenderer renderer, float degrees, bool load = false)
        {
            if (load)
            {
                renderer.Load(Yard().Scene, frameCamera: false);
                renderer.Lighting.Environment = null;
                (renderer.Lighting.Bloom, renderer.Lighting.AmbientOcclusion) = (0, 0);
                var camera = renderer.Camera;
                (camera.Target, camera.Radius, camera.Alpha, camera.Beta, camera.Far) = (new Vector3(0, 1, 0), 9, MathF.PI / 2, 1.25f, 200);
            }
            var angle = .6f + degrees * MathF.PI / 180;
            renderer.Lighting.SunDirection = new Vector3(MathF.Sin(angle), -.8f, MathF.Cos(angle));
            return (renderer.Render(192, 128, 0), renderer.ShadowPasses.Rendered);
        }
        var first = Draw(held, 0, load: true);
        Assert.Equal(3, first.Drawn);
        Assert.Equal(Draw(exact, 0, load: true).Image.Rgba, first.Image.Rgba);
        // 0.3 degrees: within the step. No cascade is drawn; shading follows the light, so the image changes a little.
        var within = Draw(held, .3f);
        var comparison = within.Image.Compare(Draw(exact, .3f).Image);
        output.WriteLine($"0.3 degrees held: {within.Drawn} passes, against exact {comparison}");
        Assert.Equal(0, within.Drawn);
        Assert.True(comparison.MeanDifference < .3, $"{comparison}");
        // 1 degree: past the step. The cascades are fitted to the light's own direction again: the exact image.
        var past = Draw(held, 1);
        Assert.Equal(3, past.Drawn);
        Assert.Equal(Draw(exact, 1).Image.Rgba, past.Image.Rgba);
        Assert.Empty(NativeGpu.Problems(held));
    }

    [SkippableFact]
    public void AShadowMeshCastsNearlyTheSameShadowWithFarFewerVertices()
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1, ShadowMapSize = 1024 });
        RenderedImage Draw(Mesh? proxy, bool caster = true)
        {
            var scene = new Scene();
            var ball = scene.Add(new Node("ball") { Translation = new(0, 1.2f, 0), Mesh = MeshBuilder.ToMesh("ball", MeshBuilder.Sphere(1, 48, 24)), ShadowMesh = proxy });
            ball.Visible = caster;
            renderer.Load(scene, frameCamera: false);
            renderer.Lighting.Environment = null;
            (renderer.Lighting.Bloom, renderer.Lighting.AmbientOcclusion) = (0, 0);
            var camera = renderer.Camera;
            (camera.Target, camera.Radius, camera.Alpha, camera.Beta, camera.Far) = (new Vector3(0, .5f, 0), 9, MathF.PI / 2, 1.0f, 100);
            return renderer.Render(192, 128, 0);
        }
        var own = Draw(null);
        var simple = Draw(MeshBuilder.ToMesh("proxy", MeshBuilder.Sphere(1, 12, 6)));
        var none = Draw(new Mesh { Name = "nothing" });
        var empty = Draw(null, caster: false);
        var (proxied, shadow, without) = (simple.Compare(own), own.Compare(none), none.Compare(empty));
        output.WriteLine($"a 12 x 6 sphere casting for a 48 x 24 one: {proxied}; the shadow itself: {shadow}; a proxy without primitives against no ball: {without}");
        // The proxy's silhouette is a coarser polygon: shadow edge pixels differ, nothing else.
        Assert.True(proxied.MeanDifference < .06 && proxied.OffShare < .001, $"{proxied}");
        // A proxy without primitives casts nothing, so the ball's shadow is what the comparison would lose.
        Assert.True(shadow.MeanDifference > 3 * proxied.MeanDifference && shadow.MeanDifference > .1, $"{shadow}");
        Assert.Empty(NativeGpu.Problems(renderer));
    }
}
