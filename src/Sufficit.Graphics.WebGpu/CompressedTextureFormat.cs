namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// A GPU-compressed format a KTX2 / Basis Universal texture can be transcoded to. The table is owned by C#; the executor
/// takes the first entry whose feature the device has.
/// </summary>
/// <param name="Feature">WebGPU feature that enables the format.</param>
/// <param name="Basis">Target id for the Basis transcoder (<c>basist::transcoder_texture_format</c>).</param>
/// <param name="Format">WebGPU texture format without the <c>-srgb</c> suffix.</param>
/// <param name="BlockBytes">Bytes per 4x4 block.</param>
internal sealed record CompressedTextureFormat(string Feature, int Basis, string Format, int BlockBytes)
{
    /// <summary>
    /// Preference order: BC7 (desktop), ASTC 4x4 (mobile, Apple), ETC2 (older mobile). All keep alpha and stay compressed
    /// in video memory at 8 bits per pixel, a quarter of RGBA8. Without any of them the texture is transcoded to RGBA8.
    /// </summary>
    internal static CompressedTextureFormat[] Preferred { get; } =
    [
        new("texture-compression-bc", 6, "bc7-rgba-unorm", 16),
        new("texture-compression-astc", 10, "astc-4x4-unorm", 16),
        new("texture-compression-etc2", 1, "etc2-rgba8unorm", 16),
    ];
}
