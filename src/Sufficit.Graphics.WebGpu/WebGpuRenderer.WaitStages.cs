using System.Diagnostics;

namespace Sufficit.Graphics.WebGpu;

public sealed partial class WebGpuRenderer
{
    private enum WaitStage { Start, Callback, Environment, Reload, Textures, Materials, Meshes, Pipelines, Other }

    // Raw Stopwatch time: rounding each stage to TimeSpan ticks would make their sum fall short of the whole wait.
    private readonly long[] _waitStages = new long[(int)WaitStage.Other + 1];
    private long _waitMark;

    private FrameWaitTimings WaitTimings => new(WaitMs(0), WaitMs(1), WaitMs(2), WaitMs(3), WaitMs(4), WaitMs(5), WaitMs(6), WaitMs(7), WaitMs(8));

    private double WaitMs(int stage) => StopwatchMs(_waitStages[stage]);

    private static double StopwatchMs(long elapsed) => elapsed * 1000.0 / Stopwatch.Frequency;

    // Gives the time since the previous mark to a stage. Uploads outside a waiting frame (a load) are not counted.
    private void MarkWait(WaitStage stage)
    {
        if (_asyncStarted == 0) return;
        var now = Stopwatch.GetTimestamp();
        _waitStages[(int)stage] += now - _waitMark;
        _waitMark = now;
    }
}
