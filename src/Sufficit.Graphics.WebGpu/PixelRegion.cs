namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// A rectangle of a frame in pixels from its top left corner. A width or height of 0 extends to the image's edge, so the
/// default value is the whole image; a region reaching beyond the image is cut at its edge.
/// </summary>
/// <param name="X">Left edge.</param>
/// <param name="Y">Top edge.</param>
/// <param name="Width">Width, or 0 for the rest of the row.</param>
/// <param name="Height">Height, or 0 for the rest of the image.</param>
public readonly record struct PixelRegion(int X, int Y, int Width, int Height)
{
    /// <summary>The whole image.</summary>
    public static PixelRegion Full => default;
}
