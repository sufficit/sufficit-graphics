using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.WebGpu;
using Sufficit.Graphics.WebGpu.Native;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

// C18 T1 on the GPU: the native executor reports with the browser's codes, and Messages stays as their text.
[Trait(TestCategory.Name, TestCategory.Gpu)]
[Collection(GpuCollection.Name)]
public class NativeDiagnosticsTests(ITestOutputHelper output)
{
    [SkippableFact]
    public void AnUnreadableTextureIsReportedWithItsId()
    {
        using var renderer = NativeGpu.Create(output);
        var raised = new List<WebGpuDiagnostic>();
        renderer.Diagnostic += raised.Add;
        var broken = new Texture { Image = new Image { Data = new byte[] { 0x89, 0x50, 0x4e, 0x47, 1, 2, 3 }, MimeType = "image/png" } };
        var material = new Material { BaseColorTexture = new TextureReference { Texture = broken } };
        var scene = new Scene();
        scene.Add(new Node("box") { Mesh = MeshBuilder.ToMesh("box", MeshBuilder.Box(Vector3.One, material)) });
        renderer.Load(scene);
        renderer.Render(32, 32);
        renderer.Render(32, 32);
        var texture = Assert.Single(renderer.Diagnostics);
        Assert.Equal((WebGpuDiagnosticCode.TextureDecodeFailed, WebGpuDiagnosticSeverity.Warning, WebGpuDiagnosticSource.Native, 0),
            (texture.Code, texture.Severity, texture.Source, texture.ResourceId));
        Assert.Equal("image/png", texture.Detail);
        Assert.Equal(texture, Assert.Single(raised));
        Assert.Equal([texture.Message], renderer.Messages);
    }

    [SkippableFact]
    public void AnInvalidResourceIsAValidationDiagnostic()
    {
        // A cascade shadow map beyond every adapter's texture limit: Dawn's error scope catches the invalid texture.
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { ShadowMapSize = 1 << 17 });
        renderer.Load(TestScenes.Box());
        renderer.Render(32, 32);
        foreach (var d in renderer.Diagnostics) output.WriteLine(d.ToString());
        Assert.Contains(renderer.Diagnostics, d => d is { Code: WebGpuDiagnosticCode.Validation, Severity: WebGpuDiagnosticSeverity.Error });
    }
}
