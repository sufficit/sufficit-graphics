namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Collects the diagnostics of one renderer, shared by the browser and the native renderer. Repeats (same code, resource
/// and message) raise the event once and only raise the count, so a broken shader or a failing frame cannot flood the
/// application. The most recent distinct reports are kept for overlays and tests. Thread-safe: Dawn may report device
/// loss from another thread.
/// </summary>
internal sealed class DiagnosticLog
{
    /// <summary>Distinct reports kept in <see cref="Recent"/>; older ones are dropped first.</summary>
    internal const int Capacity = 64;
    private readonly object _gate = new();
    private readonly List<WebGpuDiagnostic> _recent = [];
    private readonly Dictionary<(WebGpuDiagnosticCode, int?, string), int> _counts = [];

    /// <summary>Raised on the first occurrence of each distinct report.</summary>
    internal event Action<WebGpuDiagnostic>? Raised;

    /// <summary>Reports received, repeats included.</summary>
    internal int Total { get; private set; }

    /// <summary>A snapshot of the most recent distinct reports, oldest first, with their counts.</summary>
    internal IReadOnlyList<WebGpuDiagnostic> Recent
    {
        get { lock (_gate) return [.. _recent]; }
    }

    /// <summary>Records a report and raises <see cref="Raised"/> when it is new.</summary>
    /// <param name="diagnostic">The report.</param>
    /// <param name="count">How many occurrences it stands for so far (the browser forwards repeats at powers of two).</param>
    internal void Report(WebGpuDiagnostic diagnostic, int count = 1)
    {
        bool fresh;
        lock (_gate)
        {
            var key = (diagnostic.Code, diagnostic.ResourceId, diagnostic.Message);
            fresh = !_counts.TryGetValue(key, out var seen);
            var total = Math.Max(seen + 1, count);
            Total += total - seen;
            WebGpuTelemetry.Reported(diagnostic.Code, total - seen);
            // A long session with ever-new messages (validation text with changing ids) must not grow without bound.
            if (fresh && _counts.Count >= 16 * Capacity) _counts.Clear();
            _counts[key] = total;
            var index = _recent.FindIndex(d => d.Code == diagnostic.Code && d.ResourceId == diagnostic.ResourceId && d.Message == diagnostic.Message);
            if (index >= 0) _recent[index] = _recent[index] with { Count = total };
            else
            {
                if (_recent.Count == Capacity) _recent.RemoveAt(0);
                _recent.Add(diagnostic with { Count = total });
            }
        }
        if (fresh) Raised?.Invoke(diagnostic);
    }

    /// <summary>Messages of the recent reports, oldest first (the native renderer's <c>Messages</c>).</summary>
    internal IReadOnlyList<string> Messages
    {
        get { lock (_gate) return _recent.ConvertAll(d => d.Message); }
    }
}
