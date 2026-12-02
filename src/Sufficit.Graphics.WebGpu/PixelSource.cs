namespace Sufficit.Graphics.WebGpu;

/// <summary>Which image of a frame a pixel readback copies.</summary>
public enum PixelSource
{
    /// <summary>
    /// The final image, as on the screen: after bloom, ambient occlusion, fog, tone mapping and the display encoding, at the
    /// canvas (or native output) size. RGBA8.
    /// </summary>
    Output = 0,
    /// <summary>
    /// The linear HDR scene colour the output pass reads, before bloom, exposure and tone mapping, at the render size
    /// (smaller than the output under dynamic resolution). RGBA16F.
    /// </summary>
    LinearScene = 1,
}
