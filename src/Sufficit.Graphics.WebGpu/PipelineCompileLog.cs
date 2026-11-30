using System.Diagnostics;

namespace Sufficit.Graphics.WebGpu;

/// <summary>The last pipeline compilations of a renderer (both renderers), and the <c>graphics.pipelines.compile</c> histogram.</summary>
internal sealed class PipelineCompileLog
{
    /// <summary>Compilations kept.</summary>
    internal const int Capacity = 8;

    private readonly Lock _gate = new();
    private readonly List<PipelineCompilation> _recent = [];

    /// <summary>The kept compilations, oldest first.</summary>
    internal IReadOnlyList<PipelineCompilation> Recent
    {
        get { lock (_gate) return [.. _recent]; }
    }

    internal void Record(PipelineCompilation compilation)
    {
        lock (_gate)
        {
            if (_recent.Count == Capacity) _recent.RemoveAt(0);
            _recent.Add(compilation);
        }
        WebGpuTelemetry.PipelineCompile.Record(compilation.Ms, new TagList { { "background", compilation.Background } });
    }

    /// <summary>The browser executor's fact (<c>pipelines</c> kind of <c>OnDiagnostic</c>): count, features as hex, ms, background flag.</summary>
    internal void Record(string? count, string? features, int ms, int background)
    {
        var hex = features is { Length: > 2 } && features.StartsWith("0x", StringComparison.Ordinal) ? features[2..] : features;
        if (!int.TryParse(count, out var pipelines) || !uint.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out var bits)) return;
        Record(new PipelineCompilation(bits, pipelines, ms, background != 0));
    }
}
