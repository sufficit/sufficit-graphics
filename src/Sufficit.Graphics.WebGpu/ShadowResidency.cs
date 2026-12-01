namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Which shadow arrays the executor keeps: the cascade, spot, point and tint targets, allocated on first use and released
/// when turned off or idle. The header carries the result; <see cref="GpuMemoryEstimator"/> reads the same state, so the
/// estimate follows the allocation.
/// </summary>
internal sealed class ShadowResidency
{
    /// <summary>
    /// Frames a shadow array stays allocated after the last frame that drew into it (about two seconds at 60 fps), so a
    /// light that leaves the view for a moment does not reallocate its map. Arrays turned off in <see cref="SceneLighting"/>
    /// (<c>Shadows</c>, a zero budget, <c>TransmissiveShadows</c>) are released on the next frame.
    /// </summary>
    internal const int ReleaseFrames = 120;

    /// <summary>Cascade layers (their size is the renderer's shadow map size).</summary>
    internal ShadowTarget Cascades { get; } = new();

    /// <summary>Spot-light layers.</summary>
    internal ShadowTarget Spots { get; } = new();

    /// <summary>Point-light face layers.</summary>
    internal ShadowTarget Points { get; } = new();

    /// <summary>Transmissive tint layers.</summary>
    internal ShadowTarget Tint { get; } = new();

    /// <summary>
    /// Decides which depth arrays (cascades, spot and point lights) the executor keeps this frame. A layer capacity of 0
    /// tells the executor to release that array and bind its 1x1 stand-in.
    /// </summary>
    internal void UpdateDepth(SceneLighting lighting, int cascadePasses, int spotPasses, int pointPasses)
    {
        var spotBudget = lighting.Shadows ? Math.Clamp(lighting.SpotShadows, 0, SpotShadowPlanner.MaxSpotShadows) : 0;
        var pointBudget = lighting.Shadows ? Math.Clamp(lighting.PointShadows, 0, PointShadowPlanner.MaxPointShadows) : 0;
        Cascades.Keep(lighting.Shadows ? CascadeShadows.MaxCascades : 0, 1, cascadePasses > 0);
        Spots.Keep(spotBudget, Math.Max(16, lighting.SpotShadowMapSize), spotPasses > 0);
        Points.Keep(pointBudget * 6, Math.Max(16, lighting.PointShadowMapSize), pointPasses > 0);
    }

    /// <summary>Decides the transmissive tint layers (a size of 0 releases them), after the passes counted theirs.</summary>
    internal void UpdateTint(SceneLighting lighting, int tintLayers) =>
        Tint.Grow(lighting.Shadows && lighting.TransmissiveShadows ? tintLayers : -1, (int)TintPasses.Size(lighting));
}
