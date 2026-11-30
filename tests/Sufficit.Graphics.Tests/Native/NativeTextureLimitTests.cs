using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.WebGpu;
using Sufficit.Graphics.WebGpu.Native;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

// C18 leftovers on the GPU: a texture wider than the device allows is halved instead of failing validation, and the
// observable gauges read the native renderer.
[Trait(TestCategory.Name, TestCategory.Gpu)]
[Collection(GpuCollection.Name)]
public class NativeTextureLimitTests(ITestOutputHelper output)
{
    [SkippableFact]
    public void ATextureAboveTheDeviceLimitIsHalvedAndReported()
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1, ShadowMapSize = 256 });
        // 32768 texels wide: above every adapter's default limit (8192, and 16384 where devices allow more).
        const int width = 32768;
        var rgba = new byte[width * 2 * 4];
        for (var i = 0; i < rgba.Length; i += 4) (rgba[i], rgba[i + 1], rgba[i + 2], rgba[i + 3]) = (40, 200, 40, 255);
        var texture = new Texture { Image = new Image { Data = PngEncoder.Encode(width, 2, rgba), MimeType = "image/png" } };
        var material = new Material { BaseColorTexture = new TextureReference { Texture = texture }, MetallicFactor = 0 };
        var scene = new Scene();
        scene.Add(new Node("box") { Mesh = MeshBuilder.ToMesh("box", MeshBuilder.Box(Vector3.One, material)) });
        renderer.Load(scene);
        var image = renderer.Render(64, 64);
        foreach (var d in renderer.Diagnostics) output.WriteLine(d.ToString());
        var tooLarge = Assert.Single(renderer.Diagnostics, d => d.Code == WebGpuDiagnosticCode.TextureTooLarge);
        Assert.Equal(0, tooLarge.ResourceId);
        Assert.DoesNotContain(renderer.Diagnostics, d => d.Severity == WebGpuDiagnosticSeverity.Error);
        // The box is green where the texture lands (centre pixel).
        var centre = (32 * 64 + 32) * 4;
        output.WriteLine($"centre {image.Rgba[centre]}, {image.Rgba[centre + 1]}, {image.Rgba[centre + 2]}");
        Assert.True(image.Rgba[centre + 1] > image.Rgba[centre] + 20);
    }

    [SkippableFact]
    public void GaugesReadTheNativeRenderer()
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1, ShadowMapSize = 256 });
        renderer.Load(TestScenes.Everything());
        renderer.Render(96, 64);
        IRendererGauges gauges = renderer;
        var seen = RendererGaugeTests.Collect(gauges.Id, "native");
        output.WriteLine(string.Join(", ", seen.Select(p => $"{p.Key} {p.Value}")));
        Assert.Equal(renderer.Memory.Total, seen["graphics.memory.resident"]);
        Assert.Equal(renderer.Draws, seen["graphics.draws"]);
        Assert.True(seen["graphics.instances"] > 0);
        renderer.Dispose();
        Assert.Empty(RendererGaugeTests.Collect(gauges.Id, "native"));
    }
}
