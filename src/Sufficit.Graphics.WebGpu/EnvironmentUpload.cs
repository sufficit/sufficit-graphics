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
    // Uploads prepared while their map was generated (the procedural sky, row by row within the frame budget), so Prepare
    // costs nothing for them; weak keys, so a dropped map takes its upload with it.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<EnvironmentMap, EnvironmentUpload> Prepared = new();
    private static readonly Lazy<byte[]> SharedLut = new(() => BrdfLut.ToHalf(BrdfLut.Generate(LutTexels, 256), 2, 4, 0));

    /// <summary>Downsamples large maps to 1024 texels wide, projects the irradiance and lists the specular roughness levels.</summary>
    internal static EnvironmentUpload Prepare(EnvironmentMap environment)
    {
        if (Prepared.TryGetValue(environment, out var ready)) return ready;
        using var activity = WebGpuTelemetry.Source.StartActivity("graphics.environment.prepare");
        var source = environment;
        while (source.Width > 1024) source = source.Downsample();
        // Maps that ask for a small cube are smooth (a procedural sky): half their resolution is plenty for SH9 irradiance.
        var sh = source.Width > 256 || (environment.CubeSize is not null && source.Width > 64) ? source.Downsample().IrradianceSH9() : source.IrradianceSH9();
        return Build(environment, source.Width, source.Height, BrdfLut.ToHalf(source.Rgb, 3, 4), sh, SpecularMipLevels, PrefilterSamples);
    }

    /// <summary>
    /// Records the upload of a map whose half-float texels (RGBA) and SH9 irradiance were computed while it was generated,
    /// as <see cref="Prepare"/> would compute them, with <paramref name="levels"/> specular mips (roughness 0 to 1) prefiltered
    /// with <paramref name="samples"/> base samples (<see cref="SkyDetail"/>). The arrays are kept by reference: a generator
    /// that writes them again for a later map (the sky's pooled maps) remembers the map once.
    /// </summary>
    internal static EnvironmentUpload Remember(EnvironmentMap environment, byte[] half, Vector3[] irradiance, int levels = SpecularMipLevels,
        int samples = PrefilterSamples)
    {
        var upload = Build(environment, environment.Width, environment.Height, half, irradiance, levels, samples);
        Prepared.AddOrUpdate(environment, upload);
        return upload;
    }

    private static EnvironmentUpload Build(EnvironmentMap environment, int width, int height, byte[] half, Vector3[] sh, int levels, int samples)
    {
        var roughness = new float[levels];
        for (var level = 0; level < levels; level++) roughness[level] = (float)level / (levels - 1);
        // A map may ask for a smaller cube (EnvironmentMap.CubeSize: the procedural sky uses 128); the base cube that the
        // prefilter reads keeps twice the specular size.
        var specular = environment.CubeSize is { } size ? (int)BitOperations.RoundUpToPowerOf2((uint)Math.Clamp(size, 16, 512)) : SpecularCubeSize;
        var baseSize = specular == SpecularCubeSize ? BaseCubeSize : specular * 2;
        return new EnvironmentUpload(width, height, half, baseSize, specular, roughness, samples, LutTexels, SharedLut.Value, sh);
    }
}
