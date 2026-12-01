using System.Runtime.CompilerServices;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Dynamic resolution (<see cref="DynamicResolution"/>): picks the render size of each frame from the measured time
/// between frames. The scale moves in whole steps from <see cref="DynamicResolution.MaxScale"/> down to
/// <see cref="DynamicResolution.MinScale"/>, so render targets are only reallocated when a step changes. Hysteresis: a
/// step down needs the smoothed frame time 15% above the target after the last change settled; a step up needs the time
/// predicted at the larger size (scaled by the pixel ratio) 15% below it, after two seconds' worth of frames. A step down
/// that did not make frames at least 8% faster (a frame bound by something other than pixels) is undone and the scale stays
/// at or above that step for a while. Allocation-free per frame.
/// </summary>
internal sealed class RenderScale(DynamicResolution? settings)
{
    // Frames ignored after a change (the reallocation and the frames already in flight), then frames averaged before deciding.
    internal const int Warmup = 4, Settle = 20, UpSettle = 60, Blocked = 600;
    private const double Down = 1.15, Up = .85, MinGain = .92, Smoothing = .1;
    private readonly int _levels = settings is null ? 0 : (int)Math.Ceiling((settings.MaxScale - settings.MinScale) / settings.Step - 1e-4);
    private int _level, _frames, _floor = -1, _floorFrames;
    private double _average = -1, _before = -1;

    /// <summary>The render scale per axis of the next frame (1 without dynamic resolution).</summary>
    internal float Scale => settings is null ? 1 : ScaleOf(_level);

    /// <summary>The smoothed time between frames in milliseconds (negative before the first measurement).</summary>
    internal double AverageMs => _average;

    private float ScaleOf(int level) => Math.Max(settings!.MinScale, settings.MaxScale - level * settings.Step);

    /// <summary>Feeds the time since the previous frame and returns the render size for a canvas of <paramref name="width"/> by <paramref name="height"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal (int Width, int Height) Next(double seconds, int width, int height)
    {
        if (settings is null) return (width, height);
        Measure(seconds * 1000);
        var scale = ScaleOf(_level);
        return scale >= 1 ? (width, height) : (Math.Max(1, (int)MathF.Round(width * scale)), Math.Max(1, (int)MathF.Round(height * scale)));
    }

    private void Measure(double ms)
    {
        if (_floorFrames > 0 && --_floorFrames == 0) _floor = -1;
        if (++_frames <= Warmup || ms <= 0) return;
        ms = Math.Min(ms, 250);
        _average = _average < 0 ? ms : _average + (ms - _average) * Smoothing;
        if (_frames < Warmup + Settle) return;
        var target = settings!.TargetFrameTime;
        if (_before > 0)
        {
            // The first decision after a step down: undo it when it bought too little.
            var gained = _average <= _before * MinGain;
            _before = -1;
            if (!gained)
            {
                (_floor, _floorFrames) = (_level - 1, Blocked);
                Change(_level - 1);
                return;
            }
        }
        if (_average > target * Down && _level < _levels && (_floor < 0 || _level < _floor))
        {
            _before = _average;
            Change(_level + 1);
        }
        else if (_level > 0 && _frames >= Warmup + UpSettle)
        {
            var ratio = ScaleOf(_level - 1) / ScaleOf(_level);
            if (_average * ratio * ratio < target * Up) Change(_level - 1);
        }
    }

    private void Change(int level)
    {
        (_level, _frames, _average) = (level, 0, -1);
    }
}
