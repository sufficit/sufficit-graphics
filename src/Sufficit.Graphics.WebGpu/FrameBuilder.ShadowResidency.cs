namespace Sufficit.Graphics.WebGpu;

internal sealed partial class FrameBuilder
{
    /// <summary>
    /// Frames a shadow array stays allocated after the last frame that drew into it (about two seconds at 60 fps), so a
    /// light that leaves the view for a moment does not reallocate its map. Arrays turned off in <see cref="SceneLighting"/>
    /// (<c>Shadows</c>, a zero budget, <c>TransmissiveShadows</c>) are released on the next frame.
    /// </summary>
    internal const int ShadowReleaseFrames = 120;

    private readonly ShadowTarget _cascadeTarget = new(), _spotTarget = new(), _pointTarget = new(), _tintTarget = new();

    /// <summary>Cascade layers the executor holds (0: not allocated); their size is the renderer's shadow map size.</summary>
    internal int CascadeLayers => _cascadeTarget.Layers;

    /// <summary>Spot-light layers the executor holds and their size in texels (0 layers: not allocated).</summary>
    internal (int Layers, int Size) SpotTargets => (_spotTarget.Layers, _spotTarget.Size);

    /// <summary>Point-light face layers the executor holds and their size in texels (0 layers: not allocated).</summary>
    internal (int Layers, int Size) PointTargets => (_pointTarget.Layers, _pointTarget.Size);

    /// <summary>Transmissive tint layers the executor holds and their size in texels (0 layers: not allocated).</summary>
    internal (int Layers, int Size) TintTargets => (_tintTarget.Layers, _tintTarget.Size);

    // Decides which shadow arrays the executor keeps this frame. The header carries the result: a layer capacity of 0 (or a
    // tint size of 0) tells the executor to release that array and bind its 1x1 stand-in. GpuMemoryEstimator reads the same
    // state, so the estimate follows the allocation.
    private void UpdateShadowResidency(SceneLighting lighting, int cascadePasses, int spotPasses, int pointPasses)
    {
        var spotBudget = lighting.Shadows ? Math.Clamp(lighting.SpotShadows, 0, MaxSpotShadows) : 0;
        var pointBudget = lighting.Shadows ? Math.Clamp(lighting.PointShadows, 0, MaxPointShadows) : 0;
        _cascadeTarget.Keep(lighting.Shadows ? MaxCascades : 0, 1, cascadePasses > 0);
        _spotTarget.Keep(spotBudget, Math.Max(16, lighting.SpotShadowMapSize), spotPasses > 0);
        _pointTarget.Keep(pointBudget * 6, Math.Max(16, lighting.PointShadowMapSize), pointPasses > 0);
        _tintTarget.Grow(lighting.Shadows && lighting.TransmissiveShadows ? _tintLayers : -1, (int)TintSize(lighting));
    }
}
