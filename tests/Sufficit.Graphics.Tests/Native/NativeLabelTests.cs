using Sufficit.Graphics.WebGpu;
using Sufficit.Graphics.WebGpu.Native;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

// C18 T8 on the GPU: labelled objects, labelled passes in debug groups, and RenderDoc captures when RenderDoc is there.
[Trait(TestCategory.Name, TestCategory.Gpu)]
[Collection(GpuCollection.Name)]
public class NativeLabelTests(ITestOutputHelper output)
{
    /// <summary>Path of librenderdoc.so or renderdoc.dll for the capture test (on Linux also register its Vulkan layer).</summary>
    private const string RenderDocVariable = "SUFFICIT_GRAPHICS_RENDERDOC";

    [SkippableFact]
    public void LabelsAndDebugGroupsLeaveTheImageAndTheDiagnosticsAlone()
    {
        RenderedImage Render(bool labels)
        {
            using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1, ShadowMapSize = 512, Labels = labels, GpuTiming = true });
            renderer.Load(TestScenes.Everything());
            var image = renderer.Render(160, 120, .1);
            Assert.Empty(renderer.Diagnostics);
            return image;
        }
        var plain = Render(labels: false);
        var labelled = Render(labels: true);
        Assert.Equal(0, labelled.Compare(plain).MeanDifference, 3);
    }

    [SkippableFact]
    public void WithoutRenderDocACaptureIsRefusedWithAReason()
    {
        Skip.If(Environment.GetEnvironmentVariable(RenderDocVariable) is { Length: > 0 }, "RenderDoc is configured for this run.");
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1 });
        Assert.False(renderer.RenderDocAvailable);
        Assert.False(renderer.CaptureNextFrame(Path.Combine(Path.GetTempPath(), "sg-capture"), out var reason));
        output.WriteLine(reason);
        Assert.Contains("RenderDoc", reason);
        renderer.Load(TestScenes.Box());
        renderer.Render(32, 32);
        Assert.Null(renderer.LastCapture);
    }

    [SkippableFact]
    public void RenderDocCapturesTheNextFrame()
    {
        var library = Environment.GetEnvironmentVariable(RenderDocVariable);
        Skip.If(string.IsNullOrEmpty(library), $"Set {RenderDocVariable} to librenderdoc.so (and register its Vulkan layer) to capture a frame.");
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1, ShadowMapSize = 512, Labels = true, RenderDocLibrary = library });
        Assert.True(renderer.RenderDocAvailable);
        renderer.Load(TestScenes.Everything());
        var template = Path.Combine(Path.GetTempPath(), $"sg-capture-{Environment.ProcessId}");
        Assert.True(renderer.CaptureNextFrame(template, out _));
        renderer.Render(160, 120, .1);
        output.WriteLine($"capture: {renderer.LastCapture}");
        Assert.NotNull(renderer.LastCapture);
        Assert.True(File.Exists(renderer.LastCapture));
        Assert.True(new FileInfo(renderer.LastCapture!).Length > 1024);
    }
}
