using System.Numerics;
using System.Runtime.CompilerServices;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// The point lights that get cube shadows this frame (the budget of <see cref="SceneLighting.PointShadows"/>) and the six
/// face projections of each.
/// </summary>
internal sealed class PointShadowPlanner(FrameScene scene)
{
    /// <summary>Most point lights with cube shadows in one frame (six layers each).</summary>
    internal const int MaxPointShadows = 4;

    private readonly List<PointShadow> _pointShadows = [], _pointShadowPool = [];
    private readonly List<(int Index, float Score)> _shadowCandidates = [];
    private readonly ShadowSlots _slots = new(MaxPointShadows);

    // Faces are widened so that three texels on each side lie beyond 90°: the Poisson filter (1.5 texels, plus the bilinear
    // footprint) stays inside one face.
    private const float PointFaceMargin = 6;

    // Face directions and up vectors in the shader's order (+X, -X, +Y, -Y, +Z, -Z); the shader picks the face by the
    // major axis and projects with that face's matrix, so the up vectors only need to be consistent.
    private static readonly (Vector3 Forward, Vector3 Up)[] CubeFaces =
    [
        (Vector3.UnitX, -Vector3.UnitY), (-Vector3.UnitX, -Vector3.UnitY), (Vector3.UnitY, Vector3.UnitZ),
        (-Vector3.UnitY, -Vector3.UnitZ), (Vector3.UnitZ, -Vector3.UnitY), (-Vector3.UnitZ, -Vector3.UnitY),
    ];

    /// <summary>
    /// Picks up to <see cref="SceneLighting.PointShadows"/> point lights whose reach is on screen, strongest first
    /// (intensity over the squared distance to the camera), and builds the six face projections of each. Faces are
    /// three texels per side wider than 90° so the filter never reads past a face edge. A light chosen again keeps its
    /// layers (<see cref="ShadowSlots"/>).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal List<PointShadow> Prepare(SceneLighting lighting, List<Node> lights, Frustum cameraFrustum, Vector3 eye)
    {
        var result = _pointShadows;
        result.Clear();
        var budget = Math.Clamp(lighting.PointShadows, 0, MaxPointShadows);
        if (!lighting.Shadows || budget == 0) return result;
        var candidates = _shadowCandidates;
        candidates.Clear();
        for (var i = 0; i < lights.Count; i++)
        {
            var light = lights[i].Light!;
            if (light.Kind != LightKind.Point || light.Intensity <= 0) continue;
            var position = scene.World(lights[i]).Translation;
            var reach = PointReach(light);
            if (!cameraFrustum.Intersects(new BoundingBox(position - new Vector3(reach), position + new Vector3(reach)))) continue;
            var peak = Math.Max(light.Color.X, Math.Max(light.Color.Y, light.Color.Z)) * light.Intensity;
            candidates.Add((i, peak / Math.Max(1, Vector3.DistanceSquared(position, eye))));
        }
        // Strongest first; equal scores keep the light order, so the choice is deterministic.
        candidates.Sort(static (a, b) => a.Score != b.Score ? b.Score.CompareTo(a.Score) : a.Index - b.Index);
        var size = Math.Max(16, lighting.PointShadowMapSize);
        var fov = 2 * MathF.Atan(1 + PointFaceMargin / size);
        var count = Math.Min(budget, candidates.Count);
        // Lights chosen again keep their layers, so cached faces stay valid while the camera reorders the scores.
        var order = _slots.Assign(candidates, count, lights);
        for (var slot = 0; slot < count; slot++)
        {
            var index = candidates[order[slot]].Index;
            var position = scene.World(lights[index]).Translation;
            var reach = PointReach(lights[index].Light!);
            var projection = Matrix4x4.CreatePerspectiveFieldOfView(fov, 1, Math.Max(.02f, reach * .005f), reach);
            if (_pointShadowPool.Count == result.Count) _pointShadowPool.Add(new PointShadow());
            var shadow = _pointShadowPool[result.Count];
            (shadow.LightIndex, shadow.Node) = (index, lights[index]);
            for (var f = 0; f < 6; f++)
                shadow.Faces[f] = Matrix4x4.CreateLookAt(position, position + CubeFaces[f].Forward, CubeFaces[f].Up) * projection;
            result.Add(shadow);
        }
        return result;
    }

    // Shadow distance of a point light: its range, else where the inverse-square falloff drops below 0.005 (capped).
    internal static float PointReach(Light light)
    {
        if (light.Range is > 0 and var range) return range;
        var peak = Math.Max(light.Color.X, Math.Max(light.Color.Y, light.Color.Z)) * light.Intensity;
        return Math.Clamp(MathF.Sqrt(peak / .005f), 1, 200);
    }

    // The light's own fixture (its node and the node it hangs from) would enclose it: it does not cast its shadow.
    internal static bool IsFixture(DrawItem item, PointShadow light) =>
        ReferenceEquals(item.Node, light.Node) || ReferenceEquals(item.Node, light.Node.Parent);

    /// <summary>Width of a point-light shadow texel per metre along the face axis: texels widen linearly with distance.</summary>
    internal static float PointTexelPerMetre(SceneLighting lighting) =>
        2 * (1 + PointFaceMargin / Math.Max(16, lighting.PointShadowMapSize)) / Math.Max(16, lighting.PointShadowMapSize);

    /// <summary>Slot + 1 of light <paramref name="light"/> among the point-light cube shadows (0 when it has none).</summary>
    internal static int PointSlot(List<PointShadow> shadows, int light)
    {
        for (var p = 0; p < shadows.Count; p++) if (shadows[p].LightIndex == light) return p + 1;
        return 0;
    }
}
