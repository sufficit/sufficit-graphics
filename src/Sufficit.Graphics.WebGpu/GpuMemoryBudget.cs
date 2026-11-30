using System.Globalization;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Compares <see cref="GpuMemory"/> estimates with an optional budget and reports
/// <see cref="WebGpuDiagnosticCode.MemoryBudgetExceeded"/> once per crossing: going above raises it, and only dropping
/// below the budget again arms it for the next crossing. Shared by the browser and the native renderer, which check after
/// uploads and when the frame size changes (an estimate walks the resource lists, so never per frame).
/// </summary>
internal sealed class GpuMemoryBudget(WebGpuDiagnosticSource source)
{
    private bool _over;

    /// <summary>Checks <paramref name="memory"/> against <paramref name="budget"/> (bytes; null or 0 disables the check).</summary>
    /// <returns>The diagnostic to report on an upward crossing, otherwise null.</returns>
    internal WebGpuDiagnostic? Check(GpuMemory memory, long? budget)
    {
        if (budget is not > 0) { _over = false; return null; }
        var over = memory.Total > budget.Value;
        var crossed = over && !_over;
        _over = over;
        if (!crossed) return null;
        var text = string.Create(CultureInfo.InvariantCulture,
            $"Estimated GPU memory {Mib(memory.Total):0.0} MiB exceeds the budget of {Mib(budget.Value):0.0} MiB: {memory}");
        return new WebGpuDiagnostic(WebGpuDiagnosticCode.MemoryBudgetExceeded, WebGpuDiagnosticSeverity.Warning, source, text,
            string.Create(CultureInfo.InvariantCulture, $"{memory.Total} > {budget.Value} bytes"));
    }

    private static double Mib(long bytes) => bytes / 1048576.0;
}
