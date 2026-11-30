namespace Sufficit.Graphics.WebGpu.Native.Ktx2;

/// <summary>Enables KTX2 / Basis Universal textures in <see cref="NativeRenderer"/>.</summary>
public static class NativeRendererOptionsKtx2Extensions
{
    /// <summary>Sets <see cref="NativeRendererOptions.Ktx2Transcoder"/> to a <see cref="BasisKtx2Transcoder"/>.</summary>
    /// <returns>The same options, for chaining.</returns>
    public static NativeRendererOptions UseKtx2(this NativeRendererOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Ktx2Transcoder ??= new BasisKtx2Transcoder();
        return options;
    }
}
