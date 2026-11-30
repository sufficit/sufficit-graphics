using Sufficit.Graphics.WebGpu;
using Sufficit.Graphics.WebGpu.Native;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

// C18 T5 on the GPU: NativeRendererOptions.MemoryBudget raises MemoryBudgetExceeded once, and nothing with room to spare.
[Trait(TestCategory.Name, TestCategory.Gpu)]
[Collection(GpuCollection.Name)]
public class NativeMemoryBudgetTests(ITestOutputHelper output)
{
    [SkippableFact]
    public void ATightBudgetIsReportedOnce()
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1, ShadowMapSize = 512, MemoryBudget = 1048576 });
        renderer.Load(TestScenes.Everything());
        for (var i = 0; i < 3; i++) renderer.Render(96, 64, .1);
        renderer.Render(128, 96, .1);
        var reports = renderer.Diagnostics.Where(d => d.Code == WebGpuDiagnosticCode.MemoryBudgetExceeded).ToList();
        foreach (var d in reports) output.WriteLine(d.ToString());
        Assert.Single(reports);
        Assert.Equal(1, reports[0].Count);
    }

    [SkippableFact]
    public void ARoomyBudgetStaysQuiet()
    {
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1, ShadowMapSize = 512, MemoryBudget = 1L << 40 });
        renderer.Load(TestScenes.Everything());
        renderer.Render(96, 64, .1);
        Assert.Empty(renderer.Diagnostics);
    }
}
