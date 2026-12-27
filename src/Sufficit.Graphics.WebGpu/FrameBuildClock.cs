using System.Diagnostics;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Splits the time of a packet build among its stages: each mark gives the time since the previous one to a stage, and a
/// stage may be marked more than once per frame. Allocates nothing after construction.
/// </summary>
internal sealed class FrameBuildClock
{
    private readonly long[] _ticks = new long[(int)FrameStage.World + 1];
    private readonly double[] _smoothed = new double[(int)FrameStage.World + 1];
    private long _last;

    /// <summary>The smoothed time of each stage.</summary>
    internal FrameBuildTimings Timings => new(_smoothed[0], _smoothed[1], _smoothed[2], _smoothed[3], _smoothed[4], _smoothed[5], _smoothed[6],
        _smoothed[7]);

    /// <summary>Starts measuring; time before it belongs to no stage.</summary>
    internal void Start() => Start(Stopwatch.GetTimestamp());

    /// <summary>Gives the time since the last mark (or start) to <paramref name="stage"/>.</summary>
    internal void Mark(FrameStage stage) => Mark(stage, Stopwatch.GetTimestamp());

    internal void Start(long now) => _last = now;

    internal void Mark(FrameStage stage, long now)
    {
        _ticks[(int)stage] += now - _last;
        _last = now;
    }

    /// <summary>Ends the frame: blends its times into the smoothed ones.</summary>
    internal void Finish()
    {
        for (var stage = 0; stage < _ticks.Length; stage++)
        {
            _smoothed[stage] = _smoothed[stage] * .9 + _ticks[stage] * 1000.0 / Stopwatch.Frequency * .1;
            _ticks[stage] = 0;
        }
    }
}
