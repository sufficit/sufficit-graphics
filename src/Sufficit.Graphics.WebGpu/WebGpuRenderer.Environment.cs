using Microsoft.JSInterop;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.WebGpu;

public sealed partial class WebGpuRenderer
{
    private const int BaseCubeSize = 256, SpecularCubeSize = 128, SpecularMipLevels = 6, PrefilterSamples = 96, LutSize = 32;
    private static readonly Lazy<byte[]> Lut = new(() => BrdfLut.ToHalf(BrdfLut.Generate(LutSize, 256), 2, 4, 0));
    private EnvironmentMap? _uploadedEnvironment;

    /// <summary>
    /// Replaces the image-based lighting. C# prepares the equirectangular data, the SH9 irradiance and the BRDF LUT;
    /// the GPU projects it to a cube and prefilters the specular mips with C#-provided WGSL. Null disables IBL.
    /// </summary>
    public async Task SetEnvironmentAsync(EnvironmentMap? environment)
    {
        Lighting.Environment = environment;
        _uploadedEnvironment = environment;
        if (environment is null)
        {
            Lighting.EnvironmentSH = null;
            await _handle.InvokeVoidAsync("clearEnvironment");
            return;
        }
        var source = environment;
        while (source.Width > 1024) source = source.Downsample();
        var sh = source.Width > 256 ? source.Downsample().IrradianceSH9() : source.IrradianceSH9();
        var roughness = Enumerable.Range(0, SpecularMipLevels).Select(level => (float)level / (SpecularMipLevels - 1)).ToArray();
        await _handle.InvokeVoidAsync("createEnvironment", source.Width, source.Height, BrdfLut.ToHalf(source.Rgb, 3, 4),
            BaseCubeSize, SpecularCubeSize, roughness, PrefilterSamples, LutSize, Lut.Value);
        Lighting.EnvironmentSH = sh;
        Lighting.EnvironmentMipLevels = SpecularMipLevels;
    }
}
