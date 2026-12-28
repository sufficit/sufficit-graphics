using Sufficit.Graphics.WebGpu;
using Sufficit.Graphics.WebGpu.Native;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

[Trait(TestCategory.Name, TestCategory.Gpu)]
[Collection(GpuCollection.Name)]
public class NativeFogLightTests(ITestOutputHelper output)
{
    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void DirectionalScatteringMatchesPerStepLighting(bool shadows)
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1, ShadowMapSize = 256 });
        var scene = TestScenes.Forest(25);
        scene.Weather.FogDensity = .075f;
        scene.Weather.Anisotropy = .4f;
        scene.Add(new Node("key")
        {
            Rotation = Quaternion.CreateFromYawPitchRoll(.45f, -.4f, 0),
            Light = new Light { Kind = LightKind.Directional, Intensity = 4, Color = new(1, .2f, .1f) }
        });
        scene.Add(new Node("fill")
        {
            Rotation = Quaternion.CreateFromYawPitchRoll(-.6f, -.8f, 0),
            Light = new Light { Kind = LightKind.Directional, Intensity = 2, Color = new(.2f, .3f, 1) }
        });
        scene.Add(new Node("lantern")
        {
            Translation = new(0, 2, 3),
            Light = new Light { Kind = LightKind.Point, Intensity = 25, Range = 10, Color = new(.15f, 1, .15f) }
        });
        renderer.Lighting.Shadows = shadows;
        renderer.Load(scene);
        (renderer.Camera.Radius, renderer.Camera.Beta) = (14, 1.3f);
        var grouped = renderer.Render(192, 128);

        // The reference evaluates each directional light at every fog sample, including its visibility and phase.
        // Both paths use the same fog density, local lights, surface shading and camera.
        var module = WgslSources.Get("output", 1);
        const string constantLight = "var scattered = constantLight;";
        const string shadow = "if (hasShadow) { scattered += sunRadiance * fogShadow(p); }";
        Assert.Contains(constantLight, module, StringComparison.Ordinal);
        Assert.Contains(shadow, module, StringComparison.Ordinal);
        var reference = module.Replace(constantLight, "var scattered = ambient * 0.25;", StringComparison.Ordinal)
            .Replace(shadow, "for (var i = 0u; i < count; i++) { scattered += lightAt(g.lights[i], select(1.0, fogShadow(p), hasShadow && i32(i) == shadowIndex), p, view); }",
                StringComparison.Ordinal);
        renderer.ReloadShaders(new Dictionary<string, string> { ["output"] = reference });
        var perStep = renderer.Render(192, 128);
        var difference = grouped.Compare(perStep, threshold: 2);
        Assert.True(difference.MeanDifference < .02 && difference.OffShare == 0, difference.ToString());

        // Confirm the fog contributes visibly in both cases, so an empty fog pass cannot satisfy the comparison.
        scene.Weather.FogDensity = 0;
        Assert.True(perStep.Compare(renderer.Render(192, 128)).MeanDifference > 1);
        Assert.Empty(NativeGpu.Problems(renderer));
    }

    // One shadow tap per fog sample against the 3x3 filter, at the most and the fewest steps.
    [SkippableTheory]
    [InlineData(32, 1)]
    [InlineData(8, 2)]
    public void SingleTapFogShadowMatchesTheFilteredLookup(int steps, int scale)
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions
            { SampleCount = 1, ShadowMapSize = 1024, FogSteps = steps, FogScale = scale });
        var scene = TestScenes.Forest(25);
        scene.Weather.FogDensity = .03f;
        scene.Add(new Node("sun")
        {
            Rotation = Quaternion.CreateFromYawPitchRoll(.45f, -.4f, 0),
            Light = new Light { Kind = LightKind.Directional, Intensity = 4 }
        });
        renderer.Lighting.Shadows = true;
        renderer.Load(scene);
        (renderer.Camera.Radius, renderer.Camera.Beta) = (14, 1.3f);
        var single = renderer.Render(192, 128);

        var module = WgslSources.Get("output", 1, false, 16, steps);
        const string tap = "sunRadiance * fogShadow(p)";
        Assert.Contains(tap, module, StringComparison.Ordinal);
        renderer.ReloadShaders(new Dictionary<string, string>
            { ["output"] = module.Replace(tap, "sunRadiance * shadow(p, vec3f(0.0))", StringComparison.Ordinal) });
        var filtered = renderer.Render(192, 128);
        var difference = single.Compare(filtered, threshold: 8);
        output.WriteLine(difference.ToString());
        Assert.True(difference.MeanDifference < .5 && difference.OffShare < .01, difference.ToString());

        // The shafts must be visible, or the comparison would prove nothing. The tap stays referenced so the shadow bindings keep their layout.
        renderer.ReloadShaders(new Dictionary<string, string>
            { ["output"] = module.Replace(tap, "sunRadiance * max(fogShadow(p), 1.0)", StringComparison.Ordinal) });
        Assert.True(filtered.Compare(renderer.Render(192, 128)).MeanDifference > .5);
        Assert.Empty(NativeGpu.Problems(renderer));
    }

    [SkippableTheory]
    [InlineData(1000, false, false)]
    [InlineData(4, false, false)]
    [InlineData(1000, true, false)]
    [InlineData(1000, true, true)]
    [InlineData(4, true, true)]
    public void ClosedFormFogMatchesTheMarch(float falloff, bool lantern, bool shadows)
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1, ShadowMapSize = 256 });
        var scene = TestScenes.Forest(25);
        (scene.Weather.FogDensity, scene.Weather.FogHeightFalloff) = (.03f, falloff);
        if (lantern)
            scene.Add(new Node("lantern")
            {
                Translation = new(0, 2, 3),
                Light = new Light { Kind = LightKind.Point, Intensity = 25, Range = 4, Color = new(.15f, 1, .15f) }
            });
        if (shadows)
            scene.Add(new Node("sun")
            {
                Rotation = Quaternion.CreateFromYawPitchRoll(.45f, -.4f, 0),
                Light = new Light { Kind = LightKind.Directional, Intensity = 4 }
            });
        renderer.Lighting.Shadows = shadows;
        renderer.Load(scene);
        (renderer.Camera.Radius, renderer.Camera.Beta) = (14, 1.3f);
        var direct = renderer.Render(192, 128);

        var module = WgslSources.Get("output", 1);
        const string shortcut = "let alone = lightsIntegrateAlone(origin, view, total);";
        Assert.Contains(shortcut, module, StringComparison.Ordinal);
        renderer.ReloadShaders(new Dictionary<string, string> { ["output"] = module.Replace(shortcut, "let alone = false;", StringComparison.Ordinal) });
        var marched = renderer.Render(192, 128);
        var difference = direct.Compare(marched, threshold: 3);
        output.WriteLine(difference.ToString());
        Assert.True(difference.MeanDifference < .5 && difference.OffShare < .01, difference.ToString());

        scene.Weather.FogDensity = 0;
        Assert.True(marched.Compare(renderer.Render(192, 128)).MeanDifference > 1);
        Assert.Empty(NativeGpu.Problems(renderer));
    }

    // Half-resolution fog against the full-resolution integration, with and without cascade shadows, MSAA and a scene
    // rendered below the output size (dynamic resolution).
    [SkippableTheory]
    [InlineData(1, false, 1f)]
    [InlineData(1, true, 1f)]
    [InlineData(4, true, 1f)]
    [InlineData(4, true, .5f)]
    public void HalfResolutionFogStaysCloseToFullResolution(int samples, bool shadows, float renderScale)
    {
        RenderedImage Draw(int fogScale, float density)
        {
            using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = samples, ShadowMapSize = 256, FogScale = fogScale });
            var scene = TestScenes.Forest(25);
            scene.Weather.FogDensity = density;
            scene.Add(new Node("lantern")
            {
                Translation = new(0, 2, 3),
                Light = new Light { Kind = LightKind.Point, Intensity = 25, Range = 10, Color = new(.15f, 1, .15f) }
            });
            renderer.Lighting.Shadows = shadows;
            renderer.Load(scene);
            (renderer.Camera.Radius, renderer.Camera.Beta) = (14, 1.3f);
            renderer.RenderScale = renderScale;
            // Odd sizes: the last block of each row and column is incomplete.
            var image = renderer.Render(193, 127);
            Assert.Empty(NativeGpu.Problems(renderer));
            return image;
        }

        var full = Draw(1, .03f);
        var half = Draw(2, .03f);
        var difference = half.Compare(full, threshold: 8);
        output.WriteLine(difference.ToString());
        Assert.NotEqual(full.Rgba, half.Rgba);
        Assert.True(difference.MeanDifference < 1.5 && difference.OffShare < .03, difference.ToString());
        // Without fog there is no fog pass and the divisor changes nothing.
        Assert.True(full.Compare(Draw(1, 0)).MeanDifference > 1);
        Assert.Equal(Draw(1, 0).Rgba, Draw(2, 0).Rgba);
    }

    [SkippableTheory]
    [InlineData(8, 1)]
    [InlineData(16, 4)]
    public async Task LowerFogStepCaptureReplaysItsOwnOutputShader(int steps, int samples)
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { FogSteps = steps, SampleCount = samples, ShadowMapSize = 256 });
        var scene = TestScenes.Forest(16);
        scene.Weather.FogDensity = .08f;
        renderer.Load(scene);
        (renderer.Camera.Radius, renderer.Camera.Beta) = (14, 1.3f);
        var recording = renderer.CaptureAsync();
        var reference = renderer.Render(96, 96);
        var capture = await recording;
        Assert.Equal(steps, capture.FogSteps);
        Assert.Equal(4, capture.Version);

        using var replay = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1 });
        replay.ReloadShaders(new Dictionary<string, string> { ["bloom"] = WgslSources.Get("bloom") });
        Assert.Equal(reference.Rgba, replay.Replay(capture).Rgba);

        // Same packet, camera and lights with the original full-resolution 32-step integration.
        replay.ReloadShaders(new Dictionary<string, string> { ["output"] = WgslSources.Get("output", samples) });
        Assert.NotEqual(reference.Rgba, replay.Replay(capture).Rgba);
        Assert.Empty(NativeGpu.Problems(renderer));
        Assert.Empty(NativeGpu.Problems(replay));
    }
}
