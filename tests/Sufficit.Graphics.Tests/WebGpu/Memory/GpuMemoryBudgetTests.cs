using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

// C18 T5: an optional memory budget reports one diagnostic per upward crossing.
public class GpuMemoryBudgetTests
{
    private static GpuMemory Mib(long total) => new(total * 1048576, 0, 0, 0, 0, 0);

    [Fact]
    public void OneReportPerCrossing()
    {
        var budget = new GpuMemoryBudget(WebGpuDiagnosticSource.Native);
        long? limit = 100 * 1048576L;
        Assert.Null(budget.Check(Mib(50), limit));
        var over = budget.Check(Mib(150), limit);
        Assert.NotNull(over);
        Assert.Equal(WebGpuDiagnosticCode.MemoryBudgetExceeded, over.Code);
        Assert.Equal(WebGpuDiagnosticSeverity.Warning, over.Severity);
        Assert.Equal(WebGpuDiagnosticSource.Native, over.Source);
        Assert.StartsWith("Estimated GPU memory 150.0 MiB exceeds the budget of 100.0 MiB", over.Message);
        // Still over: no new report; below then over again: a new one.
        Assert.Null(budget.Check(Mib(160), limit));
        Assert.Null(budget.Check(Mib(90), limit));
        Assert.NotNull(budget.Check(Mib(120), limit));
    }

    [Fact]
    public void NoBudgetMeansNoCheck()
    {
        var budget = new GpuMemoryBudget(WebGpuDiagnosticSource.Browser);
        Assert.Null(budget.Check(Mib(10_000), null));
        Assert.Null(budget.Check(Mib(10_000), 0));
    }
}
