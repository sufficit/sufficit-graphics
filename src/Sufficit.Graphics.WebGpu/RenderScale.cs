using System.Runtime.CompilerServices;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Dynamic resolution (<see cref="DynamicResolution"/>): picks the scene's resolution of each frame from the measured time
/// between frames. The scale (relative to the canvas at its full pixel ratio) moves in whole steps from
/// <see cref="DynamicResolution.MaxScale"/> down to <see cref="DynamicResolution.MinScale"/>, so render targets are only
/// reallocated when a step changes. Hysteresis: a step down needs the smoothed frame time 15% above the target after the
/// last change settled; a step up needs the time predicted at the larger size (scaled by the pixel ratio) 15% below it,
/// after two seconds' worth of frames. Decisions read the mean of the last <see cref="Settle"/> frame times without the fastest and slowest tenth, so a single
/// stall (a reallocation, a pipeline compiled on first use, a canvas reconfigured) does not move them. A step down that did
/// not make frames at least 8% faster (a frame bound by something other than pixels) is undone and the scale stays at or
/// above that step for a bounded back-off (C26): <see cref="BlockMs"/> of frame time, doubled for each further useless
/// step from the same scale up to <see cref="MaxBlockMs"/>, and lifted early when frames at the kept scale become 15%
/// slower than when the step was undone (the scene changed), so a step judged useless is always retried.
/// <para>
/// The canvas (C24): once a scale below the canvas has held for <see cref="CanvasSettle"/> frames, the reduction moves to
/// the canvas backing store (<see cref="CanvasRequest"/>, header word 45), so the output pass also runs at the smaller
/// size and the compositor scales the canvas up. The executor clamps the request at
/// <see cref="DynamicResolution.MinPixelRatio"/> and reports the canvas scale it applied with each frame; the render
/// targets cover what the canvas does not. A step up beyond the canvas raises it at once. Requests are whole steps of the
/// scale, so the canvas only takes a few sizes. Allocation-free per frame.
/// </para>
/// </summary>
internal sealed partial class RenderScale(DynamicResolution? settings)
{
    // Frames ignored after a change (the reallocation and the frames already in flight), then frames measured before deciding:
    // a step down reads the trimmed mean of the last Settle frame times, a step up that of the last UpSettle.
    internal const int Warmup = 4, Settle = 20, UpSettle = 60;
    // Frames a scale below the canvas must hold before the canvas follows it (about three seconds at 30 fps).
    internal const int CanvasSettle = 90;
    // The back-off after a useless step down, in milliseconds of frame time: doubled per further useless step from the
    // same scale, up to the maximum.
    internal const double BlockMs = 4000, MaxBlockMs = 32000;
    private const double Down = 1.15, Up = .85, MinGain = .92, Rearm = 1.15;
    private const float Same = 1e-3f;
    private readonly int _levels = settings is null ? 0 : (int)Math.Ceiling((settings.MaxScale - settings.MinScale) / settings.Step - 1e-4);
    private readonly FrameWindow _window = new(UpSettle);
    private int _level, _frames, _floor = -1, _blockedLevel = -1, _strikes, _held;
    private double _average = -1, _before = -1, _blockMs, _blockedAt;
    private float _applied = 1, _request = 1;

    /// <summary>The level (0 at <see cref="DynamicResolution.MaxScale"/>) at or above which a useless step holds the scale (-1: none).</summary>
    internal int Floor => _floor;

    /// <summary>The milliseconds of frame time left before a useless step down is retried (0: not blocked).</summary>
    internal double BlockedMs => _floor < 0 ? 0 : _blockMs;

    /// <summary>The scene's resolution per axis relative to the canvas at its full pixel ratio (1 without dynamic resolution).</summary>
    internal float Scale => settings is null ? 1 : ScaleOf(_level);

    /// <summary>The render targets' scale per axis relative to the canvas as it is (1: the canvas size).</summary>
    internal float TargetScale => Math.Min(1, Scale / _applied);

    /// <summary>The canvas scale per axis the executor reported with the last frame (1: the full pixel ratio).</summary>
    internal float CanvasScale => _applied;

    /// <summary>The canvas scale per axis asked of the executor (header word 45; 1: the full pixel ratio).</summary>
    internal float CanvasRequest => _request;

    /// <summary>The trimmed mean time between frames over the last frames in milliseconds (negative before the first measurement).</summary>
    internal double AverageMs => _average;

    private float ScaleOf(int level) => Math.Max(settings!.MinScale, settings.MaxScale - level * settings.Step);

    /// <summary>
    /// Feeds the time since the previous frame and returns the render size for a canvas of <paramref name="width"/> by
    /// <paramref name="height"/>, whose backing store the executor sized at <paramref name="canvasScale"/> of its full pixel ratio.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal (int Width, int Height) Next(double seconds, int width, int height, double canvasScale = 1)
    {
        if (settings is null) return (width, height);
        var applied = canvasScale is > 0 and < 1 ? (float)canvasScale : 1f;
        if (Math.Abs(applied - _applied) > Same)
        {
            // The canvas changed size: the frame times before it no longer apply.
            _applied = applied;
            Restart();
        }
        Measure(seconds * 1000);
        var scale = ScaleOf(_level);
        Canvas(scale);
        var target = Math.Min(1, scale / _applied);
        return target >= 1 - Same ? (width, height) : (Math.Max(1, (int)MathF.Round(width * target)), Math.Max(1, (int)MathF.Round(height * target)));
    }

    // Moves the reduction to the canvas once the scale has held, and raises the canvas at once when the scale outgrows it.
    private void Canvas(float scale)
    {
        if (_held < CanvasSettle) _held++;
        if (scale > _applied + Same || (scale < _applied - Same && _held >= CanvasSettle)) _request = scale;
    }

    private void Measure(double ms)
    {
        if (ms > 0 && _floor >= 0 && (_blockMs -= Math.Min(ms, 250)) <= 0) _floor = -1;
        if (++_frames <= Warmup || ms <= 0) return;
        _window.Add(Math.Min(ms, 250));
        _average = _window.Mean(Settle);
        if (_frames < Warmup + Settle) return;
        var target = settings!.TargetFrameTime;
        if (_before > 0)
        {
            // The first decision after a step down: undo it when it bought too little, and hold the scale above it for a
            // back-off that grows while the same step keeps proving useless.
            var gained = _average <= _before * MinGain;
            var before = _before;
            _before = -1;
            if (!gained)
            {
                _strikes = _blockedLevel == _level - 1 ? _strikes + 1 : 1;
                (_floor, _blockedLevel, _blockedAt) = (_level - 1, _level - 1, before);
                _blockMs = Math.Min(MaxBlockMs, BlockMs * (1 << Math.Min(_strikes - 1, 16)));
                Change(_level - 1);
                return;
            }
            _strikes = 0;
            _blockedLevel = -1;
        }
        // Frames at the kept scale became slower than when the step was undone: the scene changed, judge again.
        if (_floor >= 0 && _level == _floor && _average > _blockedAt * Rearm) (_floor, _strikes, _blockedLevel) = (-1, 0, -1);
        if (_average > target * Down && _level < _levels && (_floor < 0 || _level < _floor))
        {
            // The time to beat: the newer half of the window too, so frames that just became slower (the mean crossed
            // the threshold with older, faster frames still in it) do not make the step look useless.
            _before = Math.Max(_average, _window.Mean(Settle / 2));
            Change(_level + 1);
        }
        else if (_level > 0 && _frames >= Warmup + UpSettle)
        {
            // A step up reads the whole window (UpSettle frames): display intervals make a short window noisy.
            var ratio = ScaleOf(_level - 1) / ScaleOf(_level);
            if (_window.Mean(UpSettle) * ratio * ratio < target * Up)
            {
                // Frames became fast: a later step down from here starts a fresh back-off.
                (_strikes, _blockedLevel) = (0, -1);
                Change(_level - 1);
            }
        }
    }

    private void Change(int level)
    {
        (_level, _frames, _average, _held) = (level, 0, -1, 0);
        _window.Clear();
    }

    // A new canvas size: measure again, and judge no pending step down by frames of another size.
    private void Restart()
    {
        (_frames, _average, _before) = (0, -1, -1);
        _window.Clear();
    }
}
