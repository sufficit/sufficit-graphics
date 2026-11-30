using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

// C18 T1: the executor reports raw facts, C# decides the code, severity and wording, and repeats are counted, not re-raised.
public class WebGpuDiagnosticTests
{
    [Theory]
    [InlineData("shader-error", WebGpuDiagnosticCode.ShaderCompilation, WebGpuDiagnosticSeverity.Error)]
    [InlineData("shader-warning", WebGpuDiagnosticCode.ShaderCompilation, WebGpuDiagnosticSeverity.Warning)]
    [InlineData("shader-info", WebGpuDiagnosticCode.ShaderCompilation, WebGpuDiagnosticSeverity.Info)]
    [InlineData("validation", WebGpuDiagnosticCode.Validation, WebGpuDiagnosticSeverity.Error)]
    [InlineData("out-of-memory", WebGpuDiagnosticCode.OutOfMemory, WebGpuDiagnosticSeverity.Error)]
    [InlineData("internal", WebGpuDiagnosticCode.Internal, WebGpuDiagnosticSeverity.Error)]
    [InlineData("device-lost", WebGpuDiagnosticCode.DeviceLost, WebGpuDiagnosticSeverity.Error)]
    [InlineData("texture", WebGpuDiagnosticCode.TextureDecodeFailed, WebGpuDiagnosticSeverity.Warning)]
    [InlineData("frame", WebGpuDiagnosticCode.FrameFailed, WebGpuDiagnosticSeverity.Error)]
    [InlineData("sync-frames", WebGpuDiagnosticCode.SyncFramesUnavailable, WebGpuDiagnosticSeverity.Info)]
    [InlineData("from-a-newer-executor", WebGpuDiagnosticCode.Other, WebGpuDiagnosticSeverity.Warning)]
    public void EveryExecutorFactHasACode(string kind, WebGpuDiagnosticCode code, WebGpuDiagnosticSeverity severity)
    {
        var callbacks = new WebGpuRenderer.Callbacks(null);
        WebGpuDiagnostic? raised = null;
        callbacks.Log.Raised += d => raised = d;
        callbacks.OnDiagnostic(kind, "boom", "detail", kind == "texture" ? 7 : -1, 3, 9);
        Assert.NotNull(raised);
        Assert.Equal((code, severity, WebGpuDiagnosticSource.Browser), (raised.Code, raised.Severity, raised.Source));
        Assert.Contains("boom", raised.Message, StringComparison.Ordinal);
        Assert.Equal(kind == "texture" ? 7 : null, raised.ResourceId);
    }

    [Fact]
    public void ShaderMessagesNameTheModuleAndPosition()
    {
        var d = BrowserDiagnosticFacts.From("shader-error", "unresolved identifier 'x'", "water", -1, 244, 62);
        Assert.Equal("WGSL water error 244:62 unresolved identifier 'x'", d.Message);
        Assert.Equal("water", d.Detail);
    }

    [Fact]
    public void RepeatsAreRaisedOnceAndCounted()
    {
        var callbacks = new WebGpuRenderer.Callbacks(null);
        var raised = new List<WebGpuDiagnostic>();
        callbacks.Log.Raised += raised.Add;
        // The executor forwards repeats at powers of two with their count.
        foreach (var count in new[] { 1, 2, 4, 8 }) callbacks.OnDiagnostic("frame", "same failure", count: count);
        callbacks.OnDiagnostic("frame", "another failure");
        Assert.Equal(2, raised.Count);
        var recent = callbacks.Log.Recent;
        Assert.Equal([8, 1], recent.Select(d => d.Count));
        Assert.Equal(9, callbacks.Log.Total);
        Assert.EndsWith("(×8)", recent[0].ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void TheRecentListIsBounded()
    {
        var log = new DiagnosticLog();
        for (var i = 0; i < DiagnosticLog.Capacity + 10; i++)
            log.Report(new WebGpuDiagnostic(WebGpuDiagnosticCode.Validation, WebGpuDiagnosticSeverity.Error, WebGpuDiagnosticSource.Native, $"error {i}"));
        Assert.Equal(DiagnosticLog.Capacity, log.Recent.Count);
        Assert.Equal("error 10", log.Recent[0].Message);
        Assert.Equal(log.Recent.Select(d => d.Message), log.Messages);
    }

    [Fact]
    public void CodesKeepTheirValues()
    {
        // Applications may store or compare the numbers: they are part of the public contract (append only).
        int[] expected = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17];
        WebGpuDiagnosticCode[] codes = [WebGpuDiagnosticCode.Other, WebGpuDiagnosticCode.ShaderCompilation, WebGpuDiagnosticCode.Validation,
            WebGpuDiagnosticCode.OutOfMemory, WebGpuDiagnosticCode.Internal, WebGpuDiagnosticCode.DeviceLost, WebGpuDiagnosticCode.TextureDecodeFailed,
            WebGpuDiagnosticCode.Ktx2Unavailable, WebGpuDiagnosticCode.FrameFailed, WebGpuDiagnosticCode.EnvironmentFailed,
            WebGpuDiagnosticCode.SyncFramesUnavailable, WebGpuDiagnosticCode.MemoryBudgetExceeded,
            WebGpuDiagnosticCode.DeviceRecovering, WebGpuDiagnosticCode.DeviceRestored, WebGpuDiagnosticCode.DeviceRecoveryFailed,
            WebGpuDiagnosticCode.UnsupportedExtension, WebGpuDiagnosticCode.AssetInfo, WebGpuDiagnosticCode.TextureTooLarge];
        Assert.Equal(expected, codes.Select(c => (int)c));
        Assert.Equal(codes.Length, Enum.GetValues<WebGpuDiagnosticCode>().Length);
    }
}
