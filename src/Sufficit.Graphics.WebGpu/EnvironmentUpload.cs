using System.Numerics;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Everything an executor needs to build the image-based lighting, decided in C# once for every backend: the
/// equirectangular source (half floats), the cube sizes, the roughness per specular mip, the prefilter sample count,
/// the BRDF LUT and the SH9 irradiance that goes into the globals.
/// </summary>
internal sealed record EnvironmentUpload(int Width, int Height, byte[] Equirect, int BaseSize, int SpecularSize, float[] Roughness,
    int Samples, int LutSize, byte[] Lut, Vector3[] Irradiance)
{
    // The roughness-1 mip also gives the diffuse irradiance (WgslShaders irradianceIbl), so it keeps 16x16 texels per
    // face: at 4x4 (7 levels) bilinear interpolation of a contrasty studio lit a camera-facing surface 16% too bright.
    internal const int BaseCubeSize = 512, SpecularCubeSize = 256, SpecularMipLevels = 5, PrefilterSamples = 96, LutTexels = 32;
    private static readonly Lazy<byte[]> SharedLut = new(() => BrdfLut.ToHalf(BrdfLut.Generate(LutTexels, 256), 2, 4, 0));

    /// <summary>Downsamples large maps to 1024 texels wide, projects the irradiance and lists the specular roughness levels.</summary>
    internal static EnvironmentUpload Prepare(EnvironmentMap environment)
    {
        using var activity = WebGpuTelemetry.Source.StartActivity("graphics.environment.prepare");
        var source = environment;
        while (source.Width > 1024) source = source.Downsample();
        var sh = source.Width > 256 ? source.Downsample().IrradianceSH9() : source.IrradianceSH9();
        var roughness = new float[SpecularMipLevels];
        for (var level = 0; level < SpecularMipLevels; level++) roughness[level] = (float)level / (SpecularMipLevels - 1);
        return new EnvironmentUpload(source.Width, source.Height, BrdfLut.ToHalf(source.Rgb, 3, 4), BaseCubeSize, SpecularCubeSize, roughness,
            PrefilterSamples, LutTexels, SharedLut.Value, sh);
    }
}
