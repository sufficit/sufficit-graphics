namespace Sufficit.Graphics.WebGpu;

/// <summary>GPU time of one kind of pass in a frame, measured with timestamp queries.</summary>
/// <param name="Kind">The pass kind.</param>
/// <param name="Count">How many passes of that kind the frame encoded (cascades, point-light faces, bloom steps).</param>
/// <param name="Ms">Their summed GPU time in milliseconds.</param>
public sealed record PassTiming(RenderPassKind Kind, int Count, double Ms)
{
    /// <summary>Debug label of a pass kind, as the executors label their passes and debug groups.</summary>
    public static string Label(RenderPassKind kind) => kind switch
    {
        RenderPassKind.CascadeShadow => "cascade shadow",
        RenderPassKind.SpotShadow => "spot shadow",
        RenderPassKind.PointShadow => "point shadow",
        RenderPassKind.TransmissiveShadow => "transmissive shadow",
        RenderPassKind.Reflection => "reflection",
        RenderPassKind.Opaque => "opaque",
        RenderPassKind.SceneCopy => "scene copy",
        RenderPassKind.Transparent => "transparent",
        RenderPassKind.Bloom => "bloom",
        RenderPassKind.Output => "output",
        RenderPassKind.AmbientOcclusion => "ambient occlusion",
        RenderPassKind.Culling => "culling",
        RenderPassKind.Fog => "fog",
        _ => kind.ToString(),
    };

    /// <inheritdoc />
    public override string ToString() => FormattableString.Invariant($"{Label(Kind)} {Ms:0.00} ms{(Count > 1 ? $" ×{Count}" : "")}");
}
