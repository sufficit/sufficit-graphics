using System.Diagnostics;

namespace Sufficit.Graphics.WebGpu;

internal sealed partial class FrameBuilder
{
    private enum RebuildStage { Resources, Release, Sets, Parts }

    // Raw Stopwatch time, so that the stages add up to the whole rebuild.
    private readonly long[] _rebuildStages = new long[(int)RebuildStage.Parts + 1];
    private long _rebuildMark;

    /// <summary>Times the part tables were rebuilt because the scene's structure or materials changed.</summary>
    internal long Rebuilds { get; private set; }

    /// <summary>Total time of those rebuilds, in milliseconds.</summary>
    internal double RebuildMs => StopwatchMs(_rebuildStages.Sum());

    /// <summary>Total time of those rebuilds by stage.</summary>
    internal FrameRebuildTimings RebuildTimings => new(StopwatchMs(_rebuildStages[0]), StopwatchMs(_rebuildStages[1]),
        StopwatchMs(_rebuildStages[2]), StopwatchMs(_rebuildStages[3]));

    /// <summary>Smoothed time of searching an unchanged scene for changes, in milliseconds.</summary>
    internal double ScanMs { get; private set; }

    private static double StopwatchMs(long elapsed) => elapsed * 1000.0 / Stopwatch.Frequency;

    private void MarkRebuild(RebuildStage stage)
    {
        var now = Stopwatch.GetTimestamp();
        _rebuildStages[(int)stage] += now - _rebuildMark;
        _rebuildMark = now;
    }

    // A changed scene is flattened again in the same call, which would hide what the search itself takes.
    private void MarkScan(long started, bool structure)
    {
        if (structure) return;
        var elapsed = StopwatchMs(Stopwatch.GetTimestamp() - started);
        ScanMs = ScanMs == 0 ? elapsed : ScanMs + (elapsed - ScanMs) * .1;
    }
}
