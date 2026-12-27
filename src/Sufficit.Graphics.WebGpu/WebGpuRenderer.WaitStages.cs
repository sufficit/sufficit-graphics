using System.Diagnostics;

namespace Sufficit.Graphics.WebGpu;

public sealed partial class WebGpuRenderer
{
    private enum WaitStage { Start, Callback, Environment, Reload, Textures, Materials, Meshes, Pipelines, Other }

    private readonly double[] _waitStages = new double[(int)WaitStage.Other + 1];
    private long _waitMark;

    private FrameWaitTimings WaitTimings => new(_waitStages[0], _waitStages[1], _waitStages[2], _waitStages[3], _waitStages[4],
        _waitStages[5], _waitStages[6], _waitStages[7], _waitStages[8]);

    // Gives the time since the previous mark to a stage. Uploads outside a waiting frame (a load) are not counted.
    private void MarkWait(WaitStage stage)
    {
        if (_asyncStarted == 0) return;
        var now = Stopwatch.GetTimestamp();
        _waitStages[(int)stage] += Stopwatch.GetElapsedTime(_waitMark, now).TotalMilliseconds;
        _waitMark = now;
    }
}
