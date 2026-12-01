namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// The spot and point-light shadow budgets and map sizes of a frame: what <see cref="SceneLighting"/> asks, capped by the
/// renderer's quality (<see cref="RenderQuality.MaxSpotShadows"/> and the others; the mobile local-shadow profile, C25).
/// Budgets are 0 while shadows are off. Every reader of these values (the planners, the residency, the globals, the header,
/// the likely shader features) takes them from here.
/// </summary>
internal readonly record struct LocalShadowBudget(int Spots, int Points, int SpotSize, int PointSize)
{
    /// <summary>The budget for <paramref name="lighting"/> under <paramref name="quality"/> (null: the desktop, no caps).</summary>
    internal static LocalShadowBudget Of(SceneLighting lighting, RenderQuality? quality)
    {
        var spots = Math.Clamp(lighting.SpotShadows, 0, SpotShadowPlanner.MaxSpotShadows);
        var points = Math.Clamp(lighting.PointShadows, 0, PointShadowPlanner.MaxPointShadows);
        var (spotSize, pointSize) = (Math.Max(16, lighting.SpotShadowMapSize), Math.Max(16, lighting.PointShadowMapSize));
        if (quality is { } q)
        {
            (spots, points) = (Math.Min(spots, q.MaxSpotShadows), Math.Min(points, q.MaxPointShadows));
            if (q.MaxSpotShadowMapSize > 0) spotSize = Math.Min(spotSize, Math.Max(16, q.MaxSpotShadowMapSize));
            if (q.MaxPointShadowMapSize > 0) pointSize = Math.Min(pointSize, Math.Max(16, q.MaxPointShadowMapSize));
        }
        return lighting.Shadows ? new(spots, points, spotSize, pointSize) : new(0, 0, spotSize, pointSize);
    }
}
