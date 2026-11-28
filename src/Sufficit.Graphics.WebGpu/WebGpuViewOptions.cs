namespace Sufficit.Graphics.WebGpu;

/// <summary>Options for <see cref="WebGpuRenderer"/>.</summary>
public sealed class WebGpuViewOptions
{
    /// <summary>Clear colour as linear RGBA (already display-encoded values are fine for dark backgrounds).</summary>
    public float[] ClearColor { get; set; } = [.06f, .07f, .09f, 1];
    /// <summary>MSAA sample count (1 or 4).</summary>
    public int SampleCount { get; set; } = 4;
    /// <summary>Add a ground plane under the content.</summary>
    public bool Ground { get; set; } = true;
    /// <summary>Shadow map resolution in texels (fixed for the renderer's lifetime).</summary>
    public int ShadowMapSize { get; set; } = 2048;
    /// <summary>Let the user orbit and zoom with pointer and wheel.</summary>
    public bool Interactive { get; set; } = true;
}
