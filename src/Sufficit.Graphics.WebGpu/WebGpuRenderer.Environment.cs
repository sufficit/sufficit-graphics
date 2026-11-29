using Microsoft.JSInterop;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.WebGpu;

public sealed partial class WebGpuRenderer
{
    private const int BaseCubeSize = 512, SpecularCubeSize = 256, SpecularMipLevels = 7, PrefilterSamples = 96, LutSize = 32;
    private static readonly Lazy<byte[]> Lut = new(() => BrdfLut.ToHalf(BrdfLut.Generate(LutSize, 256), 2, 4, 0));
    private EnvironmentMap? _uploadedEnvironment, _appliedEnvironment;

    /// <summary>
    /// True once <see cref="SceneLighting.Environment"/> is uploaded and its irradiance is in use (or IBL is off).
    /// Captures and tests wait for it: decoding and prefiltering a large HDR can take several frames.
    /// </summary>
    public bool EnvironmentReady => ReferenceEquals(Lighting.Environment, _appliedEnvironment);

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
            _appliedEnvironment = null;
            await _handle.InvokeVoidAsync("clearEnvironment");
            return;
        }
        var source = environment;
        while (source.Width > 1024) source = source.Downsample();
        var sh = source.Width > 256 ? source.Downsample().IrradianceSH9() : source.IrradianceSH9();
        var roughness = Enumerable.Range(0, SpecularMipLevels).Select(level => (float)level / (SpecularMipLevels - 1)).ToArray();
        await _handle.InvokeVoidAsync("createEnvironment", source.Width, source.Height, BrdfLut.ToHalf(source.Rgb, 3, 4),
            BaseCubeSize, SpecularCubeSize, roughness, PrefilterSamples, LutSize, Lut.Value);
        // A newer environment may have been requested while this one uploaded; its SH must win.
        if (!ReferenceEquals(_uploadedEnvironment, environment)) return;
        Lighting.EnvironmentSH = sh;
        _appliedEnvironment = environment;
        Lighting.EnvironmentMipLevels = SpecularMipLevels;
    }
}
