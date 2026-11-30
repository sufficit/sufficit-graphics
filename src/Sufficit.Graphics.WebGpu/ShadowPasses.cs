using System.Numerics;
using System.Runtime.CompilerServices;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// The shadow passes of a frame, in packet order: one per cascade, one per spot light, then six per point light. Each pass
/// has a light projection, a draw count and its batched casters; transmissive casters go to the pass's tint layer
/// (<see cref="TintPasses"/>). Also decides which shadow arrays stay allocated (<see cref="ShadowResidency"/>).
/// </summary>
internal sealed class ShadowPasses(DrawBatcher batcher, TintPasses tint, ShadowResidency residency)
{
    /// <summary>Shadow draws of every pass, in pass order.</summary>
    internal List<uint> Draws { get; } = [];

    /// <summary>Draw count of each pass.</summary>
    internal List<uint> Counts { get; } = [];

    /// <summary>Light projection of each pass.</summary>
    internal List<Matrix4x4> Matrices { get; } = [];

    /// <summary>Cascade passes this frame (the first passes).</summary>
    internal int CascadePasses { get; private set; }

    /// <summary>Spot-light passes this frame (after the cascades).</summary>
    internal int SpotPasses { get; private set; }

    /// <summary>Point-light face passes this frame (after the spot passes, six per light).</summary>
    internal int PointPasses => Counts.Count - CascadePasses - SpotPasses;

    /// <summary>The cascade shadow lookup is on when any cascade drew a caster.</summary>
    internal bool CascadesDrawn
    {
        get
        {
            var drawn = false;
            for (var pass = 0; pass < CascadePasses; pass++) drawn |= Counts[pass] > 0;
            return drawn;
        }
    }

    /// <summary>
    /// Builds every shadow pass of the frame. Casters are culled by the pass frustum and batched by (masked material, mesh);
    /// alpha-masked casters keep their material so the shadow pipeline can cut their silhouettes. A point light's own
    /// fixture does not cast.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal void Build(List<DrawItem> items, SceneLighting lighting, ShadowSetup shadow, List<SpotShadow> spotShadows,
        List<PointShadow> pointShadows, List<uint> instances)
    {
        var (counts, draws, matrices) = (Counts, Draws, Matrices);
        counts.Clear(); draws.Clear(); matrices.Clear();
        tint.Begin(lighting);
        var transmissive = lighting.TransmissiveShadows;
        if (shadow.Enabled)
            foreach (var matrix in shadow.Matrices)
            {
                tint.AddPass(items, matrix, null, 0, counts.Count, counts.Count, transmissive, instances);
                counts.Add(batcher.AddShadowPass(matrix, null, instances, draws));
                matrices.Add(matrix);
            }
        CascadePasses = counts.Count;
        for (var s = 0; s < spotShadows.Count; s++)
        {
            var matrix = spotShadows[s].Matrix;
            tint.AddPass(items, matrix, null, 1, s, TintPasses.SpotSlot + s, transmissive, instances);
            counts.Add(batcher.AddShadowPass(matrix, null, instances, draws));
            matrices.Add(matrix);
        }
        SpotPasses = spotShadows.Count;
        foreach (var point in pointShadows)
            foreach (var matrix in point.Faces)
            {
                var face = counts.Count - CascadePasses - SpotPasses;
                tint.AddPass(items, matrix, point, 2, face, TintPasses.PointSlot + face, transmissive, instances);
                counts.Add(batcher.AddShadowPass(matrix, point, instances, draws));
                matrices.Add(matrix);
            }
        residency.Update(lighting, CascadePasses, SpotPasses, PointPasses, tint.Layers);
    }
}
