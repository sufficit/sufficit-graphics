using System.Numerics;

namespace Sufficit.Graphics.Assets;

/// <summary>
/// Builds tangent-space normal maps (glTF convention: +X right, +Y up the image, +Z out of the surface) from height maps,
/// in C# at load time, for bump maps that come as heights (Babylon.js <c>bumpTexture</c> sources, procedural ground).
/// </summary>
public static class NormalMaps
{
    /// <summary>
    /// A raw RGBA8 normal map (<see cref="Image.FromPixels"/>) from heights in texels: the slope is the central difference
    /// of the neighbours times <paramref name="strength"/> (height units per texel), so a flat map gives (128, 128, 255).
    /// </summary>
    /// <param name="width">Width in texels.</param>
    /// <param name="height">Height in texels.</param>
    /// <param name="heights">Width x height heights, row-major from the top of the image.</param>
    /// <param name="strength">Scale of the slopes (larger is bumpier).</param>
    /// <param name="wrap">Neighbours wrap around the edges (a tiling texture); otherwise they clamp.</param>
    /// <param name="name">Optional image name.</param>
    public static Image FromHeights(int width, int height, ReadOnlySpan<float> heights, float strength = 1, bool wrap = true, string? name = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        if (heights.Length != width * height) throw new ArgumentException("Expected width * height heights.", nameof(heights));
        var rgba = new byte[width * height * 4];
        int At(int x, int y)
        {
            x = wrap ? (x % width + width) % width : Math.Clamp(x, 0, width - 1);
            y = wrap ? (y % height + height) % height : Math.Clamp(y, 0, height - 1);
            return y * width + x;
        }
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var dx = (heights[At(x + 1, y)] - heights[At(x - 1, y)]) * .5f * strength;
                // Rows go down the image while +Y of the normal map points up it.
                var dy = (heights[At(x, y - 1)] - heights[At(x, y + 1)]) * .5f * strength;
                var n = Vector3.Normalize(new Vector3(-dx, -dy, 1));
                var i = (y * width + x) * 4;
                (rgba[i], rgba[i + 1], rgba[i + 2], rgba[i + 3]) = (Encode(n.X), Encode(n.Y), Encode(n.Z), 255);
            }
        return Image.FromPixels(width, height, rgba, ImagePixelFormat.Rgba8, name);
    }

    /// <summary>
    /// A normal map from a raw height image (<see cref="ImagePixelFormat.R8"/>, or one channel of
    /// <see cref="ImagePixelFormat.Rgba8"/>); heights are the texel values in [0, 1].
    /// </summary>
    /// <param name="heightMap">A raw image (<see cref="Image.FromPixels"/>).</param>
    /// <param name="strength">Scale of the slopes: height units per texel for a height range of 1.</param>
    /// <param name="channel">The channel of an RGBA8 image that holds the height.</param>
    /// <param name="wrap">Neighbours wrap around the edges; otherwise they clamp.</param>
    public static Image FromHeightImage(Image heightMap, float strength = 1, int channel = 0, bool wrap = true)
    {
        ArgumentNullException.ThrowIfNull(heightMap);
        if (heightMap.PixelFormat is not (ImagePixelFormat.R8 or ImagePixelFormat.Rgba8))
            throw new ArgumentException("Use a raw R8 or RGBA8 image (Image.FromPixels).", nameof(heightMap));
        var texel = Image.BytesPerTexel(heightMap.PixelFormat);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(channel, texel);
        var source = heightMap.Data.Span;
        var heights = new float[heightMap.Width * heightMap.Height];
        for (var i = 0; i < heights.Length; i++) heights[i] = source[i * texel + channel] / 255f;
        return FromHeights(heightMap.Width, heightMap.Height, heights, strength, wrap, heightMap.Name is { } name ? name + " normals" : null);
    }

    private static byte Encode(float value) => (byte)MathF.Round((value * .5f + .5f) * 255);
}
