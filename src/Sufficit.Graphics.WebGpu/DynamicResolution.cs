namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Dynamic resolution: the renderer draws the scene below the canvas resolution when frames take longer than
/// <see cref="TargetFrameTime"/>, and the output pass scales it up to the canvas. C# measures the time between frames,
/// steps the render scale by <see cref="Step"/> between <see cref="MinScale"/> and <see cref="MaxScale"/> with
/// hysteresis, and sends the render size in the frame packet; the executor reallocates its render targets only when a
/// step changes it. Once a reduced scale has held for a few seconds, C# also asks for a smaller canvas backing store
/// (down to <see cref="MinPixelRatio"/>), so the output pass runs at the reduced size too and the browser's compositor
/// scales the canvas up to its CSS size. Picking, annotations, pointer input and the CSS size are unaffected.
/// </summary>
public sealed class DynamicResolution
{
    /// <summary>The frame time to hold, in milliseconds (default 33.3, 30 frames per second).</summary>
    public double TargetFrameTime { get; set; } = 1000.0 / 30;
    /// <summary>
    /// Whether <see cref="TargetFrameTime"/> is the display's refresh interval, to be held without missed refreshes (default
    /// false). Frames then never arrive faster than the target, so the time between them shows no headroom: a step down
    /// happens when the mean is 6% over the target, and a larger scale is tried when refreshes are held, and kept only if
    /// they still are. Failed tries come back after a growing wait, from 8 seconds up to 2 minutes.
    /// A browser that presents up to 10% slower than the target is held at its own interval.
    /// With <see cref="WebGpuViewOptions.GpuTiming"/> in a WebAssembly host, refreshes missed while the GPU has room to
    /// spare (a busy processor, a garbage collection) do not lower the scale.
    /// </summary>
    public bool HoldRefresh { get; set; }
    /// <summary>
    /// The smallest render scale per axis (default 0.5, a quarter of the pixels; at least 0.1). Lower floors are allowed and
    /// trade sharpness for frame time: the pixel cost follows the square of the scale (0.375 shades 56% of the pixels of 0.5,
    /// 0.25 a quarter of them), but once the canvas has reached <see cref="MinPixelRatio"/> the rest of the reduction is on the
    /// render targets and the output pass scales the scene up bilinearly, so edges, thin lines and text in textures blur, and
    /// small or thin features shimmer while the camera moves. Fixed costs per frame (shadow maps, the output pass at the
    /// canvas size, C# and JavaScript time) do not shrink. Measure on the target device before lowering it (C25 in
    /// <c>docs/activities/202612010100-mobile-performance.md</c>).
    /// </summary>
    public float MinScale { get; set; } = .5f;
    /// <summary>The largest render scale per axis (default 1, the canvas resolution).</summary>
    public float MaxScale { get; set; } = 1;
    /// <summary>The size of one step of the scale per axis (default 0.125); sizes only take these values, so targets are not reallocated for small changes.</summary>
    public float Step { get; set; } = .125f;
    /// <summary>
    /// The smallest device pixel ratio the canvas backing store is reduced to while the scene renders below the canvas
    /// (default 1, one device pixel per CSS pixel). Below the full ratio the output pass (tone mapping, bloom, ambient
    /// occlusion upsampling) runs on fewer pixels and the compositor scales the canvas up, as the output pass would have
    /// scaled the scene. A value at or above the canvas's pixel ratio keeps the canvas at its full size.
    /// </summary>
    public float MinPixelRatio { get; set; } = 1;
}
