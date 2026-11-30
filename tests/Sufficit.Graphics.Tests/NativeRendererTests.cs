using Sufficit.Graphics.Formats.Gltf;
using Sufficit.Graphics.WebGpu;
using Sufficit.Graphics.WebGpu.Native;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

// C13c: GPU tests of the native executor. They are skipped when this machine has no Dawn library or no adapter (see
// NativeGpu); the CI jobs install one (lavapipe, WARP or Metal) and require them to render.
public class NativeRendererTests(ITestOutputHelper output)
{
    private NativeRenderer Create(NativeRendererOptions? options = null) => NativeGpu.Create(output, options);

    [SkippableFact]
    public void RendersALitBoxWithoutValidationErrors()
    {
        using var renderer = Create();
        renderer.Load(NativeTestScenes.Box());
        var image = renderer.Render(96, 64);
        Assert.Empty(renderer.Messages);
        Assert.Equal(96 * 64 * 4, image.Rgba.Length);
        // The centre is the red box, the corner the background colour.
        var centre = (32 * 96 + 48) * 4;
        Assert.True(image.Rgba[centre] > 2 * image.Rgba[centre + 1], $"centre {image.Rgba[centre]},{image.Rgba[centre + 1]},{image.Rgba[centre + 2]}");
        var background = renderer.Lighting.Background;
        Assert.InRange(image.Rgba[0], (int)(background.X * 255) - 2, (int)(background.X * 255) + 2);
        // A second frame with nothing changed sends no objects and draws the same image.
        var again = renderer.Render(96, 64);
        Assert.Equal(0, again.Compare(image).MeanDifference);
    }

    [SkippableTheory]
    [InlineData(4)]
    [InlineData(1)]
    public void ReplaysEveryPassWithoutValidationErrors(int samples)
    {
        using var renderer = Create(new NativeRendererOptions { SampleCount = samples });
        renderer.Load(NativeTestScenes.Everything());
        (renderer.Camera.Radius, renderer.Camera.Beta) = (9, 1.15f);
        var image = renderer.Render(128, 96, .1);
        Assert.Empty(renderer.Messages);
        Assert.True(renderer.Draws > 10);
        Assert.Contains(image.Rgba.Where((_, i) => i % 4 == 2), b => b > 40);
        // Resizing reallocates the targets and the bind groups that sample them; under 64 pixels the bloom chain is shorter.
        renderer.Render(64, 64, .1);
        var small = renderer.Render(48, 40, .1);
        Assert.Empty(renderer.Messages);
        Assert.Contains(small.Rgba, b => b != 0);
    }

    [SkippableFact]
    public void EnvironmentCanBeSwitchedOffAndBack()
    {
        using var renderer = Create();
        renderer.Load(NativeTestScenes.Box());
        var lit = renderer.Render(48, 48);
        renderer.SetEnvironment(null);
        var hemisphere = renderer.Render(48, 48);
        renderer.SetEnvironment(Assets.EnvironmentMap.Neutral());
        Assert.Empty(renderer.Messages);
        Assert.True(lit.Compare(hemisphere).MeanDifference > 0);
        Assert.Equal(0, renderer.Render(48, 48).Compare(lit).MeanDifference, 1);
    }

    /// <summary>
    /// Parity with the browser executor: DamagedHelmet in the fidelity preset with the Render Fidelity camera against the
    /// visual-regression golden captured in Chrome (SwiftShader WebGPU). Needs SUFFICIT_GRAPHICS_MODELS pointing at a
    /// directory with DamagedHelmet.glb (tests/visual/fetch-models.sh downloads it).
    /// </summary>
    [SkippableFact]
    public void DamagedHelmetMatchesTheBrowserGolden()
    {
        var models = Environment.GetEnvironmentVariable("SUFFICIT_GRAPHICS_MODELS");
        var model = models is null ? null : Path.Combine(models, "DamagedHelmet.glb");
        Skip.If(model is null || !File.Exists(model), "Set SUFFICIT_GRAPHICS_MODELS to a directory with DamagedHelmet.glb.");
        using var renderer = Create(new NativeRendererOptions { Ground = false });
        renderer.Lighting.UseFidelityPreset();
        renderer.Load(GltfReader.Load(model), frameCamera: false);
        var camera = renderer.Camera;
        (camera.Target, camera.Radius, camera.Alpha, camera.Beta, camera.FieldOfView) = (Vector3.Zero, 3, MathF.PI / 2, MathF.PI / 2, MathF.PI / 4);
        (camera.Near, camera.Far) = (.03f, 300);
        var image = renderer.Render(640, 440);
        Assert.Empty(renderer.Messages);
        // The golden is the raw 640x440 canvas (integer CSS height since C13c9), so the images compare pixel for pixel.
        var result = image.Compare(RenderedImage.Load(Path.Combine(GoldenDirectory(), "damaged-helmet.png")));
        output.WriteLine($"mean {result.MeanDifference:0.00}, off {result.OffShare:P2}");
        // Measured on RADV 0.24 and 0.13%, on lavapipe 0.27 and 0.17% (it was 1.00 and 0.98% against a resampled capture).
        Assert.InRange(result.MeanDifference, 0, .75);
        Assert.InRange(result.OffShare, 0, .006);
    }

    private static string GoldenDirectory()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Sufficit.Graphics.slnx"))) return Path.Combine(dir.FullName, "tests", "visual", "goldens");
        throw new InvalidOperationException("Repository root not found.");
    }
}
