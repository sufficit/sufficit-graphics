namespace Sufficit.Graphics.WebGpu.Native;

/// <summary>
/// Transcodes KTX2 / Basis Universal textures (ETC1S and UASTC, with or without supercompression) for
/// <see cref="NativeRenderer"/>. The package <c>Sufficit.Graphics.WebGpu.Native.Ktx2</c> implements it with the upstream
/// Basis transcoder; set it with <c>NativeRendererOptions.UseKtx2()</c>. Without one, KTX2 textures are drawn white and
/// <see cref="NativeRenderer.Messages"/> names the package.
/// </summary>
public interface IKtx2Transcoder
{
    /// <summary>
    /// Transcodes every mip level of a KTX2 file, following the browser executor's rule: when the base level is a whole
    /// number of 4x4 blocks and <paramref name="targets"/> is not empty, to <c>targets[0]</c>, otherwise to RGBA8.
    /// </summary>
    /// <param name="data">The KTX2 file.</param>
    /// <param name="targets">
    /// Basis transcoder target ids (<c>basist::transcoder_texture_format</c>) of the block formats the device supports, in
    /// order of preference. Every one uses 16-byte 4x4 blocks.
    /// </param>
    /// <exception cref="InvalidDataException">The file is not a KTX2 file the transcoder can read.</exception>
    Ktx2Image Transcode(ReadOnlySpan<byte> data, ReadOnlySpan<int> targets);
}
