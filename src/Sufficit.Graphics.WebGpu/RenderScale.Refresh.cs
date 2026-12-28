namespace Sufficit.Graphics.WebGpu;

internal sealed partial class RenderScale
{
    // Holding the display's refresh (DynamicResolution.HoldRefresh): how far over the target the mean may be before a step
    // down, how close to it counts as held, and the gain that keeps a step down which did not reach the target.
    private const double RefreshDown = 1.06, RefreshHeld = 1.03, RefreshGain = .9;
    // How much longer than the target the display's own interval may be (see RefreshInterval).
    private const double RefreshSlack = 1.1;
    // The wait before a larger scale is tried, in milliseconds of frame time: short after a try that held, else doubled.
    // A tried scale that loses the refresh within ProvenMs counts as a failed try: it held by luck, at the limit.
    internal const double ProbeAgainMs = 2000, ProbeMs = 8000, MaxProbeMs = 120000, ProvenMs = 60000;
    private double _paced, _probeWait, _probeBack = ProbeMs, _sinceProbe = ProvenMs;
    private bool _probing;
    // The share of the target the measured GPU time may take, at the scale judged, for a missed refresh to be blamed on
    // something else. Low enough to stay safe on a GPU whose timestamps show only 60% of its real cost.
    private const double GpuRoom = .7;
    private const int GpuSettle = 20, GpuLeast = 10;
    private readonly FrameWindow _gpu = new(GpuSettle);

    /// <summary>
    /// Feeds the GPU time of an earlier frame in milliseconds (0: none arrived). Results come a few frames late, so those
    /// that may belong to the size before the last change are dropped.
    /// </summary>
    internal void MeasureGpu(double ms)
    {
        if (settings is { HoldRefresh: true } && ms > 0 && _frames >= Warmup + GpuTimings.Ring) _gpu.Add(ms);
    }

    // Whether the GPU has room to spare, so slow frames come from the processor or the browser and a smaller scale would
    // not help. Between changes the next larger scale must fit too. Without measurements: false, the pace alone decides.
    private bool GpuHasRoom(double target)
    {
        if (_gpu.Count < GpuLeast) return false;
        var ratio = _level > 0 && _before <= 0 && !_probing ? ScaleOf(_level - 1) / ScaleOf(_level) : 1;
        return _gpu.Mean(GpuSettle) * ratio * ratio < target * GpuRoom;
    }

    // The interval the browser really presents at. A tab may run a little slower than the display it was configured for
    // (17.8 ms against 16.7), whatever is drawn: judged by the nominal interval, every frame would look late and the scale
    // would fall for nothing. The median is that interval while fewer than half of the refreshes are missed; a median
    // further from the target is a slow frame, not a slow display, and leaves the target as it is.
    private double RefreshInterval(double target)
    {
        var median = _window.Median(UpSettle);
        return median > target && median <= target * RefreshSlack ? median : target;
    }

    // Reads the pace of the last frames and handles tries of a larger scale. Returns whether the common rules may decide.
    private bool Refresh(double target)
    {
        // Missed refreshes are the slowest frames, which the trimmed mean drops: count them, each up to twice the usual time.
        _paced = _window.Capped(UpSettle, 2 * Math.Max(target, _average));
        // Whole refresh intervals make a short window noisy: only frames far over the target decide before it is full,
        // and only when the GPU may be the cause: a busy processor right after a change must not lower the scale again.
        if (_frames < Warmup + UpSettle && (_before > 0 || _average <= target * Down || GpuHasRoom(target))) return false;
        if (_frames >= Warmup + UpSettle && GpuHasRoom(target)) _paced = Math.Min(_paced, target);
        if (_probing)
        {
            _probing = false;
            if (_paced > target * RefreshDown)
            {
                // The scale before the try held the refresh: return to it, canvas included, without judging the step.
                _probeWait = _probeBack = Math.Min(MaxProbeMs, _probeBack * 2);
                _canvasTried = false;
                Change(_level + 1);
                _request = ScaleOf(_level);
                return false;
            }
            (_probeWait, _sinceProbe) = (ProbeAgainMs, 0);
        }
        else if (_sinceProbe < ProvenMs)
        {
            _sinceProbe += _average;
            if (_sinceProbe >= ProvenMs) _probeBack = ProbeMs;
            else if (_before <= 0 && _paced > target * RefreshDown)
            {
                _probeBack = Math.Min(MaxProbeMs, _probeBack * 2);
                _sinceProbe = ProvenMs;
            }
        }
        if (_before > 0 || _paced > target * RefreshDown)
        {
            _probeWait = Math.Max(_probeWait, _probeBack);
            return true;
        }
        if (_level == 0 || _probeWait > 0 || _paced > target * RefreshHeld) return false;
        (_probing, _strikes, _blockedLevel) = (true, 0, -1);
        Change(_level - 1);
        return false;
    }
}
