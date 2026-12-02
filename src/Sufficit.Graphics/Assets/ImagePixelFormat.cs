namespace Sufficit.Graphics.Assets;

/// <summary>How the bytes of an <see cref="Image"/> are laid out.</summary>
public enum ImagePixelFormat
{
    /// <summary>An encoded file (PNG, JPEG, WebP, KTX2, ...): the renderers decode it.</summary>
    Encoded = 0,
    /// <summary>Raw 8-bit RGBA texels, row-major from the top (sRGB or linear, as the texture slot reads it).</summary>
    Rgba8 = 1,
    /// <summary>Raw RGBA half floats (8 bytes per texel, little-endian), linear.</summary>
    Rgba16Float = 2,
    /// <summary>Raw single-channel 8-bit texels (masks, heights), linear; shaders read (r, 0, 0, 1).</summary>
    R8 = 3,
}
