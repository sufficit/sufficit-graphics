using System.Numerics;
using System.Runtime.CompilerServices;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.WebGpu;

internal sealed partial class FrameBuilder
{
    /// <summary>Most spot lights with shadows in one frame (one layer each).</summary>
    internal const int MaxSpotShadows = 8;

    private readonly List<SpotShadow> _spotShadows = [];
    private readonly List<(int Index, float Score)> _shadowCandidates = [];

    /// <summary>
    /// Picks up to <see cref="SceneLighting.SpotShadows"/> spot lights whose cone reaches the screen, strongest first
    /// (intensity over the squared distance to the camera, like the point-light budget), and builds the perspective
    /// projection of each through its cone (a little wider, so the filter stays inside the map).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private List<SpotShadow> PrepareSpotShadows(SceneLighting lighting, List<Node> lights, Frustum cameraFrustum, Vector3 eye)
    {
        var result = _spotShadows;
        result.Clear();
        var budget = Math.Clamp(lighting.SpotShadows, 0, MaxSpotShadows);
        if (!lighting.Shadows || budget == 0) return result;
        var candidates = _shadowCandidates;
        candidates.Clear();
        for (var i = 0; i < lights.Count; i++)
        {
            var light = lights[i].Light!;
            if (light.Kind != LightKind.Spot || light.Intensity <= 0) continue;
            var world = World(lights[i]);
            var position = world.Translation;
            var direction = Vector3.Normalize(Vector3.TransformNormal(-Vector3.UnitZ, world));
            var (center, radius) = SpotBounds(position, direction, PointReach(light), light.OuterConeAngle);
            if (!cameraFrustum.Intersects(new BoundingBox(center - new Vector3(radius), center + new Vector3(radius)))) continue;
            var peak = Math.Max(light.Color.X, Math.Max(light.Color.Y, light.Color.Z)) * light.Intensity;
            candidates.Add((i, peak / Math.Max(1, Vector3.DistanceSquared(position, eye))));
        }
        // Strongest first; equal scores keep the light order, so the choice is deterministic.
        candidates.Sort(static (a, b) => a.Score != b.Score ? b.Score.CompareTo(a.Score) : a.Index - b.Index);
        var size = Math.Max(16, lighting.SpotShadowMapSize);
        for (var c = 0; c < Math.Min(budget, candidates.Count); c++)
        {
            var index = candidates[c].Index;
            var world = World(lights[index]);
            var light = lights[index].Light!;
            var position = world.Translation;
            var direction = Vector3.Normalize(Vector3.TransformNormal(-Vector3.UnitZ, world));
            var reach = PointReach(light);
            var up = MathF.Abs(Vector3.Dot(direction, Vector3.UnitY)) > .99f ? Vector3.UnitX : Vector3.UnitY;
            var view = Matrix4x4.CreateLookAt(position, position + direction, up);
            // A few texels of margin around the outer cone keep the filter footprint inside the map.
            var fov = Math.Clamp(2 * MathF.Atan(MathF.Tan(Math.Min(light.OuterConeAngle, 1.45f)) * (1 + 6f / size)) + .02f, .1f, 3f);
            var matrix = view * Matrix4x4.CreatePerspectiveFieldOfView(fov, 1, Math.Max(.02f, reach * .002f), Math.Max(1, reach));
            result.Add(new SpotShadow(index, matrix, 2 * MathF.Tan(fov / 2) / size));
        }
        return result;
    }

    /// <summary>
    /// Bounding sphere of a spot light's cone: around the cone's cap for wide cones, else the sphere through the apex and
    /// the rim of the cap.
    /// </summary>
    internal static (Vector3 Center, float Radius) SpotBounds(Vector3 position, Vector3 direction, float reach, float outerAngle)
    {
        var angle = Math.Clamp(outerAngle, 0, MathF.PI / 2);
        var cos = MathF.Cos(angle);
        if (angle > MathF.PI / 4) return (position + direction * (cos * reach), MathF.Sin(angle) * reach);
        var radius = reach / (2 * cos);
        return (position + direction * radius, radius);
    }

    // Slot + 1 of light i in a shadow list (0 when it has none).
    private static int SpotSlot(List<SpotShadow> shadows, int light)
    {
        for (var s = 0; s < shadows.Count; s++) if (shadows[s].LightIndex == light) return s + 1;
        return 0;
    }
}
