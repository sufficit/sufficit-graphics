namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Turns <see cref="SceneLighting.AmbientOcclusionQuality"/> into the occlusion pass of a frame: the resolution divisor
/// (pass graph argument and <c>ao.z</c> of the globals) and the samples per pixel (<c>ao.w</c>; 0 means no pass).
/// </summary>
internal static class OcclusionSettings
{
    /// <summary>Samples per pixel at <see cref="AmbientOcclusionQuality.High"/> and <see cref="AmbientOcclusionQuality.Medium"/>.</summary>
    internal const int Samples = 12;

    /// <summary>Samples per pixel at <see cref="AmbientOcclusionQuality.Low"/>.</summary>
    internal const int LowSamples = 6;

    /// <summary>
    /// The pass for <paramref name="lighting"/>: none (0, 0) when the strength is 0 or a debug view shows raw values
    /// (the output pass skips occlusion there), otherwise the divisor and the sample count of the quality.
    /// </summary>
    internal static (uint Scale, uint Samples) Of(SceneLighting lighting, bool mobileGpu)
    {
        if (lighting.AmbientOcclusion <= 0 || SceneLighting.IsRawDebugView(lighting.DebugView)) return (0, 0);
        return Resolve(lighting.AmbientOcclusionQuality, mobileGpu) switch
        {
            AmbientOcclusionQuality.Low => (2, LowSamples),
            AmbientOcclusionQuality.Medium => (2, Samples),
            _ => (1, Samples),
        };
    }

    /// <summary>The quality <see cref="AmbientOcclusionQuality.Automatic"/> stands for on this adapter.</summary>
    internal static AmbientOcclusionQuality Resolve(AmbientOcclusionQuality quality, bool mobileGpu) =>
        quality != AmbientOcclusionQuality.Automatic ? quality : mobileGpu ? AmbientOcclusionQuality.Medium : AmbientOcclusionQuality.High;

    /// <summary>
    /// True for mobile, tile-based GPUs, from the adapter description the executor reports (vendor, architecture and
    /// description, e.g. <c>arm valhall</c>, <c>qualcomm adreno-7xx</c>, <c>img-tec powervr</c>).
    /// </summary>
    internal static bool IsMobileAdapter(string? adapter)
    {
        if (string.IsNullOrEmpty(adapter)) return false;
        foreach (var word in adapter.Split([' ', '-', '_', '(', ')', ',', '/'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (word.Equals("arm", StringComparison.OrdinalIgnoreCase) || word.Equals("qualcomm", StringComparison.OrdinalIgnoreCase)
                || word.Equals("img", StringComparison.OrdinalIgnoreCase) || word.Equals("imagination", StringComparison.OrdinalIgnoreCase)) return true;
            if (word.StartsWith("mali", StringComparison.OrdinalIgnoreCase) || word.StartsWith("adreno", StringComparison.OrdinalIgnoreCase)
                || word.StartsWith("powervr", StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }
}
