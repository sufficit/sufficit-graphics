using System.Numerics;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Formats.Gltf;
using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.WebGpu.Native;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

// C20 V2 on the GPU: a sheet lit only from behind glows in its diffuse transmission colour.
[Trait(TestCategory.Name, TestCategory.Gpu)]
[Collection(GpuCollection.Name)]
public class NativeDiffuseTransmissionTests(ITestOutputHelper output)
{
    // A blue sheet seen from above, a sun shining up at its back, no environment and no hemisphere.
    private RenderedImage Backlit(float factor)
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1, Ground = false });
        var sheet = new Material { BaseColorFactor = new(0, 0, 1, 1), MetallicFactor = 0, RoughnessFactor = 1, DiffuseTransmissionFactor = factor, DiffuseTransmissionColorFactor = new(1, .2f, 0) };
        var scene = new Scene();
        scene.Add(new Node("sheet") { Mesh = MeshBuilder.ToMesh("sheet", MeshBuilder.Plane(2, 2, sheet)) });
        scene.Add(new Node("sun") { Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2), Light = new Light { Kind = LightKind.Directional, Intensity = 3 } });
        renderer.Load(scene);
        renderer.SetEnvironment(null);
        renderer.Lighting.HemisphereIntensity = 0;
        (renderer.Camera.Radius, renderer.Camera.Beta) = (3, .2f);
        var image = renderer.Render(64, 64, 0);
        Assert.Empty(renderer.Diagnostics);
        return image;
    }

    private static Vector3 Centre(RenderedImage image)
    {
        var sum = Vector3.Zero;
        for (var y = 24; y < 40; y++)
            for (var x = 24; x < 40; x++)
            {
                var i = (y * image.Width + x) * 4;
                sum += new Vector3(image.Rgba[i], image.Rgba[i + 1], image.Rgba[i + 2]);
            }
        return sum / 256;
    }

    [SkippableFact]
    public void ABacklitSheetGlowsInItsTransmissionColour()
    {
        var opaque = Centre(Backlit(0));
        var translucent = Centre(Backlit(1));
        output.WriteLine($"opaque {opaque}, translucent {translucent}");
        Assert.True(opaque.X < 8 && opaque.Z < 8, $"{opaque}");             // dark: the light is behind
        Assert.True(translucent.X > 60, $"{translucent}");                    // the light comes through, orange
        Assert.True(translucent.X > 1.5f * translucent.Y && translucent.Y > 2 * translucent.Z, $"{translucent}"); // orange, not the blue base
    }

    [SkippableFact]
    [Trait(TestCategory.Name, TestCategory.Samples)]
    public void TheTeacupRendersWithoutValidationErrors()
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1 });
        renderer.Load(GltfReader.Load(SampleAssets.Require("khronos", "DiffuseTransmissionTeacup", "glTF-Binary", "DiffuseTransmissionTeacup.glb")));
        var image = renderer.Render(96, 96, 0);
        Assert.Empty(NativeGpu.Problems(renderer));
        Assert.True(image.Rgba.Where((_, i) => i % 4 == 3).Count(a => a > 0) > 500);
    }
}
