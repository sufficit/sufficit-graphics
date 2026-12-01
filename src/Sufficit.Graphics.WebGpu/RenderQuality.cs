namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// The quality choices a renderer made from its options and adapter (<see cref="WebGpuRenderer.Quality"/>): the device
/// class and, for it, the values in use. Decided once at creation by C# (<c>RenderQualityDecision</c>).
/// </summary>
/// <param name="DeviceClass">The device class in use (never <see cref="DeviceClass.Automatic"/>).</param>
/// <param name="SampleCount">MSAA samples.</param>
/// <param name="ShadowMapSize">Directional shadow map resolution in texels.</param>
/// <param name="MaxShadowCascades">The most directional shadow cascades drawn.</param>
/// <param name="BloomMips">Bloom mip levels.</param>
/// <param name="MaxPixelRatio">The largest device pixel ratio of the canvas (0: the screen's own).</param>
/// <param name="AmbientOcclusion">What <see cref="AmbientOcclusionQuality.Automatic"/> stands for.</param>
/// <param name="HalfPrecision">The scene shader shades colour and BRDF terms in half precision (the device has <c>shader-f16</c>).</param>
/// <param name="DynamicResolution">Dynamic resolution settings, or null when the scene always renders at the canvas resolution.</param>
public sealed record RenderQuality(DeviceClass DeviceClass, int SampleCount, int ShadowMapSize, int MaxShadowCascades, int BloomMips,
    float MaxPixelRatio, AmbientOcclusionQuality AmbientOcclusion, bool HalfPrecision, DynamicResolution? DynamicResolution)
{
    /// <summary>A one-line summary for overlays and logs, e.g. <c>mobile, MSAA 4, shadows 1024 x2, bloom 4, AO medium, f16, dynamic 50-100%, canvas ratio down to 1</c>.</summary>
    public string Summary =>
        $"{(DeviceClass == DeviceClass.Mobile ? "mobile" : "desktop")}, MSAA {SampleCount}, shadows {ShadowMapSize} x{MaxShadowCascades}, bloom {BloomMips}, "
        + $"AO {AmbientOcclusion.ToString().ToLowerInvariant()}, {(HalfPrecision ? "f16" : "f32")}"
        + (DynamicResolution is { } d ? FormattableString.Invariant($", dynamic {d.MinScale * 100:0}-{d.MaxScale * 100:0}%, canvas ratio down to {d.MinPixelRatio:0.##}") : "");
}
