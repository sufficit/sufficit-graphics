using Sufficit.Graphics.Formats.Gltf;
using Sufficit.Graphics.WebGpu;
using Sufficit.Graphics.WebGpu.Native;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

// C13c: GPU tests of the native executor. They pass without running when this machine has no Dawn library or no adapter
// (CI installs libc++ and lavapipe so they run there on the CPU).
public class NativeRendererTests(ITestOutputHelper output)
{
    private NativeRenderer? Create(NativeRendererOptions? options = null)
    {
        if (NativeRenderer.TryCreate(out var renderer, out var reason, options)) { output.WriteLine(renderer!.Adapter); return renderer; }
        output.WriteLine($"Skipped: {reason}");
        return null;
    }

    [Fact]
    public void RendersALitBoxWithoutValidationErrors()
    {
        using var renderer = Create();
        if (renderer is null) return;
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

    [Theory]
    [InlineData(4)]
    [InlineData(1)]
    public void ReplaysEveryPassWithoutValidationErrors(int samples)
    {
        using var renderer = Create(new NativeRendererOptions { SampleCount = samples });
        if (renderer is null) return;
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

    [Fact]
    public void EnvironmentCanBeSwitchedOffAndBack()
    {
        using var renderer = Create();
        if (renderer is null) return;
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
    [Fact]
    public void DamagedHelmetMatchesTheBrowserGolden()
    {
        var models = Environment.GetEnvironmentVariable("SUFFICIT_GRAPHICS_MODELS");
        var model = models is null ? null : Path.Combine(models, "DamagedHelmet.glb");
        if (model is null || !File.Exists(model)) { output.WriteLine("Skipped: set SUFFICIT_GRAPHICS_MODELS to a directory with DamagedHelmet.glb."); return; }
        using var renderer = Create(new NativeRendererOptions { Ground = false });
        if (renderer is null) return;
        renderer.Lighting.UseFidelityPreset();
        renderer.Load(GltfReader.Load(model), frameCamera: false);
        var camera = renderer.Camera;
        (camera.Target, camera.Radius, camera.Alpha, camera.Beta, camera.FieldOfView) = (Vector3.Zero, 3, MathF.PI / 2, MathF.PI / 2, MathF.PI / 4);
        (camera.Near, camera.Far) = (.03f, 300);
        var image = renderer.Render(640, 440);
        Assert.Empty(renderer.Messages);
        var result = image.Compare(CanvasRows(RenderedImage.Load(Path.Combine(GoldenDirectory(), "damaged-helmet.png"))));
        output.WriteLine($"mean {result.MeanDifference:0.00}, off {result.OffShare:P2}");
        // Measured 0.87 and 0.77%: the rest is Chrome compositing a 441-row canvas into 440.8 CSS pixels (a resample).
        Assert.InRange(result.MeanDifference, 0, 1.5);
        Assert.InRange(result.OffShare, 0, .015);
    }

    // The 640x442 capture clips one row of page chrome above and below the canvas.
    private static RenderedImage CanvasRows(RenderedImage capture)
    {
        var row = capture.Width * 4;
        return new RenderedImage(capture.Width, capture.Height - 2, capture.Rgba.AsSpan(row, row * (capture.Height - 2)).ToArray());
    }

    private static string GoldenDirectory()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Sufficit.Graphics.slnx"))) return Path.Combine(dir.FullName, "tests", "visual", "goldens");
        throw new InvalidOperationException("Repository root not found.");
    }
}
