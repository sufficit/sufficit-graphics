namespace Sufficit.Graphics.WebGpu.Native.Ktx2;

/// <summary>Enables KTX2 / Basis Universal textures in <see cref="NativeRenderer"/>.</summary>
public static class NativeRendererOptionsKtx2Extensions
{
    /// <summary>
    /// Sets <see cref="NativeRendererOptions.Ktx2TranscoderFactory"/> so that each renderer creates its own
    /// <see cref="BasisKtx2Transcoder"/> and disposes it with itself. A transcoder already set in
    /// <see cref="NativeRendererOptions.Ktx2Transcoder"/> still wins.
    /// </summary>
    /// <returns>The same options, for chaining.</returns>
    public static NativeRendererOptions UseKtx2(this NativeRendererOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Ktx2TranscoderFactory ??= static () => new BasisKtx2Transcoder();
        return options;
    }
}
