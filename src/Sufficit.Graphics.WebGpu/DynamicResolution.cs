namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Dynamic resolution: the renderer draws the scene below the canvas resolution when frames take longer than
/// <see cref="TargetFrameTime"/>, and the output pass scales it up to the canvas. C# measures the time between frames,
/// steps the render scale by <see cref="Step"/> between <see cref="MinScale"/> and <see cref="MaxScale"/> with
/// hysteresis, and sends the render size in the frame packet; the executor reallocates its render targets only when a
/// step changes it. Picking, annotations and the canvas size are unaffected.
/// </summary>
public sealed class DynamicResolution
{
    /// <summary>The frame time to hold, in milliseconds (default 33.3, 30 frames per second).</summary>
    public double TargetFrameTime { get; set; } = 1000.0 / 30;
    /// <summary>The smallest render scale per axis (default 0.5, a quarter of the pixels).</summary>
    public float MinScale { get; set; } = .5f;
    /// <summary>The largest render scale per axis (default 1, the canvas resolution).</summary>
    public float MaxScale { get; set; } = 1;
    /// <summary>The size of one step of the scale per axis (default 0.125); sizes only take these values, so targets are not reallocated for small changes.</summary>
    public float Step { get; set; } = .125f;
}
