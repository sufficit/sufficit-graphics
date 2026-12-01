using System.Numerics;
using System.Runtime.CompilerServices;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// The shadow passes of a frame, in packet order: one per cascade, one per spot light, then six per point light. Each pass
/// has a light projection, a draw count and its batched casters; transmissive casters go to the pass's tint layer
/// (<see cref="TintPasses"/>). Also decides which shadow arrays stay allocated (<see cref="ShadowResidency"/>).
/// </summary>
internal sealed class ShadowPasses(DrawBatcher batcher, TintPasses tint, ShadowResidency residency, GpuInstanceSets? gpu = null)
{
    /// <summary>Shadow draws of the passes that run, in pass order (a pass whose layer is reused sends none).</summary>
    internal List<uint> Draws { get; } = [];

    /// <summary>Draw count of each pass as sent (0 for a pass whose layer is reused).</summary>
    internal List<uint> Counts { get; } = [];

    /// <summary>Light projection of each pass.</summary>
    internal List<Matrix4x4> Matrices { get; } = [];

    /// <summary>Whether each pass runs this frame (false: its layer still holds this pass from an earlier frame, see <see cref="ShadowCache"/>).</summary>
    internal List<bool> Rendered { get; } = [];

    // Caster draws of each pass, whether it runs or not (the cascade lookup is on when any cascade has casters).
    private readonly List<uint> _casters = [];

    /// <summary>Which layers hold their last pass (shadow map caching).</summary>
    internal ShadowCache Cache { get; } = new();

    /// <summary>Cascade passes this frame (the first passes).</summary>
    internal int CascadePasses { get; private set; }

    /// <summary>Spot-light passes this frame (after the cascades).</summary>
    internal int SpotPasses { get; private set; }

    /// <summary>Point-light face passes this frame (after the spot passes, six per light).</summary>
    internal int PointPasses => Counts.Count - CascadePasses - SpotPasses;

    /// <summary>Shadow passes that run this frame.</summary>
    internal int RenderedPasses { get; private set; }

    /// <summary>Shadow passes whose layer was reused this frame (they are not in the pass graph).</summary>
    internal int CachedPasses => Counts.Count - RenderedPasses;

    /// <summary>Cascade passes left for a later frame although their casters changed (<see cref="ShadowLayerState.Stale"/>; counted in <see cref="CachedPasses"/>).</summary>
    internal int DeferredPasses { get; private set; }

    /// <summary>Frames between redraws of cascade 1 while its casters change (<see cref="RenderQuality.ShadowCascadeInterval"/>).</summary>
    internal int CascadeInterval { get; set; } = 1;

    /// <summary>The cascade shadow lookup is on when any cascade has a caster (drawn this frame or kept from an earlier one).</summary>
    internal bool CascadesDrawn
    {
        get
        {
            var drawn = false;
            for (var pass = 0; pass < CascadePasses; pass++) drawn |= _casters[pass] > 0;
            return drawn;
        }
    }

    /// <summary>
    /// Builds every shadow pass of the frame. Casters are culled by the pass frustum and batched by (masked material, mesh);
    /// alpha-masked casters keep their material so the shadow pipeline can cut their silhouettes. A point light's own
    /// fixture does not cast. A pass whose layer already holds exactly what it would draw (<see cref="ShadowCache"/>) keeps
    /// its matrix but sends no draws and is left out of the pass graph; the transmissive tint layers always run.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal void Build(List<DrawItem> items, SceneLighting lighting, LocalShadowBudget budget, ShadowSetup shadow, List<SpotShadow> spotShadows,
        List<PointShadow> pointShadows, List<uint> instances)
    {
        var (counts, draws, matrices, rendered) = (Counts, Draws, Matrices, Rendered);
        counts.Clear(); draws.Clear(); matrices.Clear(); rendered.Clear(); _casters.Clear();
        (RenderedPasses, DeferredPasses) = (0, 0);
        tint.Begin(lighting);
        var transmissive = lighting.TransmissiveShadows;
        // The depth arrays are decided before the passes: one allocated again this frame holds nothing to reuse.
        residency.UpdateDepth(lighting, budget, shadow.Enabled ? shadow.Matrices.Length : 0, spotShadows.Count, pointShadows.Count * 6);
        Cache.Targets(residency);
        if (shadow.Enabled)
            for (var c = 0; c < shadow.Matrices.Length; c++)
            {
                var matrix = shadow.Matrices[c];
                var interval = CascadeShadows.IntervalOf(c, CascadeInterval);
                if (interval <= 1)
                {
                    tint.AddPass(items, matrix, null, 0, counts.Count, counts.Count, transmissive, instances);
                    Add(c, matrix, null, instances);
                    continue;
                }
                // A cascade redrawn every few frames: when it waits, the frame (the globals, the tint layer) uses the
                // projection and texel size it was drawn with.
                var pass = counts.Count;
                if (Add(c, matrix, null, instances, interval, shadow.TexelWorld[c], shadow.Centers[c], shadow.Radii[c]) == ShadowLayerState.Stale)
                    (matrix, shadow.TexelWorld[c]) = Cache.Drawn(c);
                shadow.Matrices[c] = matrix;
                matrices[pass] = matrix;
                tint.AddPass(items, matrix, null, 0, pass, pass, transmissive, instances);
            }
        CascadePasses = counts.Count;
        for (var s = 0; s < spotShadows.Count; s++)
        {
            var matrix = spotShadows[s].Matrix;
            tint.AddPass(items, matrix, null, 1, s, TintPasses.SpotSlot + s, transmissive, instances);
            Add(ShadowCache.SpotKey + s, matrix, null, instances);
        }
        SpotPasses = spotShadows.Count;
        foreach (var point in pointShadows)
            foreach (var matrix in point.Faces)
            {
                var face = counts.Count - CascadePasses - SpotPasses;
                tint.AddPass(items, matrix, point, 2, face, TintPasses.PointSlot + face, transmissive, instances);
                Add(ShadowCache.PointKey + face, matrix, point, instances);
            }
        residency.UpdateTint(lighting, tint.Layers);
    }

    // One pass: its casters are batched, then dropped again when its layer already holds them (or waits for its frame).
    private ShadowLayerState Add(int key, Matrix4x4 matrix, PointShadow? point, List<uint> instances, int interval = 1, float texel = 0,
        Vector3 center = default, float radius = 0)
    {
        var (firstDraw, firstInstance) = (Draws.Count, instances.Count);
        var count = batcher.AddShadowPass(matrix, point, instances, Draws);
        // GPU-culled casters: their shadow list (instances within the shadow distance) in every pass.
        if (gpu is not null) count += gpu.AddShadowDraws(Draws);
        var state = Cache.Resolve(key, matrix, texel, Draws, firstDraw, instances, interval, center, radius);
        var reused = state != ShadowLayerState.Draw;
        if (state == ShadowLayerState.Stale) DeferredPasses++;
        if (reused)
        {
            Draws.RemoveRange(firstDraw, Draws.Count - firstDraw);
            instances.RemoveRange(firstInstance, instances.Count - firstInstance);
        }
        else RenderedPasses++;
        Counts.Add(reused ? 0 : count);
        _casters.Add(count);
        Rendered.Add(!reused);
        Matrices.Add(matrix);
        return state;
    }
}
