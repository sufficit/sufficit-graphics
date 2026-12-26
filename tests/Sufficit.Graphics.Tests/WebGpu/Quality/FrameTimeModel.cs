using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

/// <summary>
/// A synthetic GPU-bound device for <see cref="RenderScale"/> (C26): the time between frames is
/// <c>fixedMs + sceneMs * scale² + outputMs * canvas²</c> (pixel costs relative to the full canvas), times a deterministic
/// noise factor, plus <see cref="StallMs"/> on the <see cref="StallFrame"/>th frame after every change of the render size
/// (render targets reallocated, a pipeline compiled on first use, a canvas reconfigured) and <see cref="ExtraMs"/> while
/// set (a transient spike). Like the executor's <c>resize()</c>, it applies the last canvas request at its floor before the
/// next frame. Allocation-free per frame.
/// </summary>
internal sealed class FrameTimeModel(RenderScale scale, double fixedMs, double sceneMs, double outputMs = 0, float floor = 1, int seed = 1)
{
    private readonly Random _random = new(seed);
    private (int, int) _size = (800, 1200);
    private int _sinceResize = int.MaxValue / 2;

    /// <summary>Relative noise amplitude: each frame time is multiplied by a uniform factor in [1 - n, 1 + n].</summary>
    internal double Noise { get; set; } = .08;
    /// <summary>The stall added to one frame after each change of the render size (0: none).</summary>
    internal double StallMs { get; set; }
    /// <summary>Which frame after a size change stalls (1 is the first frame at the new size).</summary>
    internal int StallFrame { get; set; } = 6;
    /// <summary>Milliseconds added to every frame (a transient spike while non-zero).</summary>
    internal double ExtraMs { get; set; }
    /// <summary>
    /// The display's refresh interval in milliseconds (0: none). With it, the time between frames is a whole number of
    /// intervals whose mean is the cost, as a GPU-bound browser presents (a 25 ms frame alternates 16.7 and 33.3 ms).
    /// </summary>
    internal double VsyncMs { get; set; }
    /// <summary>The chance that a frame waits <see cref="HitchMs"/> for the processor, whatever the GPU costs.</summary>
    internal double HitchChance { get; set; }
    internal double HitchMs { get; set; } = 30;
    /// <summary>How many frames in a row wait <see cref="HitchMs"/> for the processor, every 600 frames (0: none).</summary>
    internal int BurstFrames { get; set; }
    /// <summary>The share of the real GPU cost its timestamps show, three frames late (0: no GPU timing).</summary>
    internal double GpuReading { get; set; }
    internal int Missed { get; private set; }
    private readonly double[] _readings = new double[3];
    internal double SceneMs { get => sceneMs; set => sceneMs = value; }
    internal double FixedMs { get => fixedMs; set => fixedMs = value; }
    internal float Applied { get; private set; } = 1;
    internal int Changes { get; private set; }
    internal int Frame { get; private set; }

    /// <summary>The cost of a frame at a scale and canvas scale, without noise, stalls or spikes.</summary>
    internal double Cost(float s, float canvas) => fixedMs + sceneMs * s * s + outputMs * canvas * canvas;

    /// <summary>Runs <paramref name="count"/> frames; <paramref name="seen"/> (optional) collects (frame, scale) at each change.</summary>
    internal void Frames(int count, List<(int Frame, float Scale)>? seen = null)
    {
        for (var i = 0; i < count; i++)
        {
            Applied = Math.Min(1, Math.Max(scale.CanvasRequest, floor));
            var s = scale.Scale;
            var ms = Cost(s, Applied) * (1 + Noise * (2 * _random.NextDouble() - 1)) + ExtraMs;
            if (++_sinceResize == StallFrame) ms += StallMs;
            if (GpuReading > 0)
            {
                scale.MeasureGpu(_readings[Frame % 3]);
                _readings[Frame % 3] = ms * GpuReading;
            }
            if (HitchChance > 0 && _random.NextDouble() < HitchChance) ms = Math.Max(ms, HitchMs);
            if (Frame % 600 < BurstFrames) ms = Math.Max(ms, HitchMs);
            if (VsyncMs > 0)
            {
                var whole = Math.Floor(ms / VsyncMs);
                ms = (whole + (_random.NextDouble() < ms / VsyncMs - whole ? 1 : 0)) * VsyncMs;
            }
            if (VsyncMs > 0 && ms > VsyncMs * 1.5) Missed++;
            var size = scale.Next(ms / 1000, (int)MathF.Round(800 * Applied), (int)MathF.Round(1200 * Applied), Applied);
            Frame++;
            if (size != _size || s != scale.Scale)
            {
                if (size != _size) (_size, _sinceResize) = (size, 0);
                if (s != scale.Scale) { Changes++; seen?.Add((Frame, scale.Scale)); }
            }
        }
    }
}
