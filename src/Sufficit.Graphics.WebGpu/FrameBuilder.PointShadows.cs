using System.Numerics;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.WebGpu;

internal sealed partial class FrameBuilder
{
    /// <summary>Most point lights with cube shadows in one frame (six layers each).</summary>
    internal const int MaxPointShadows = 4;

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
    /// slightly wider than 90° so the 3x3 filter never reads past a face edge.
    /// </summary>
    private List<PointShadow> PreparePointShadows(SceneLighting lighting, List<Node> lights, Frustum cameraFrustum, Vector3 eye)
    {
        var result = new List<PointShadow>();
        var budget = Math.Clamp(lighting.PointShadows, 0, MaxPointShadows);
        if (!lighting.Shadows || budget == 0) return result;
        var candidates = new List<(int Index, Node Node, Vector3 Position, float Reach, float Score)>();
        for (var i = 0; i < lights.Count; i++)
        {
            var light = lights[i].Light!;
            if (light.Kind != LightKind.Point || light.Intensity <= 0) continue;
            var position = World(lights[i]).Translation;
            var reach = PointReach(light);
            if (!cameraFrustum.Intersects(new BoundingBox(position - new Vector3(reach), position + new Vector3(reach)))) continue;
            var peak = Math.Max(light.Color.X, Math.Max(light.Color.Y, light.Color.Z)) * light.Intensity;
            candidates.Add((i, lights[i], position, reach, peak / Math.Max(1, Vector3.DistanceSquared(position, eye))));
        }
        candidates.Sort(static (a, b) => b.Score.CompareTo(a.Score));
        var size = Math.Max(16, lighting.PointShadowMapSize);
        var fov = 2 * MathF.Atan(1 + 3f / size);
        foreach (var (index, node, position, reach, _) in candidates.Take(budget))
        {
            var projection = Matrix4x4.CreatePerspectiveFieldOfView(fov, 1, Math.Max(.02f, reach * .005f), reach);
            var faces = new Matrix4x4[6];
            for (var f = 0; f < 6; f++)
                faces[f] = Matrix4x4.CreateLookAt(position, position + CubeFaces[f].Forward, CubeFaces[f].Up) * projection;
            result.Add(new PointShadow(index, node, position, faces));
        }
        return result;
    }

    // Shadow distance of a point light: its range, else where the inverse-square falloff drops below 0.005 (capped).
    private static float PointReach(Light light)
    {
        if (light.Range is > 0 and var range) return range;
        var peak = Math.Max(light.Color.X, Math.Max(light.Color.Y, light.Color.Z)) * light.Intensity;
        return Math.Clamp(MathF.Sqrt(peak / .005f), 1, 200);
    }

    // The light's own fixture (its node and the node it hangs from) would enclose it: it does not cast its shadow.
    private static bool IsFixture(Item item, PointShadow light) =>
        ReferenceEquals(item.Node, light.Node) || ReferenceEquals(item.Node, light.Node.Parent);

    /// <summary>Normal offset of a point-light shadow per metre of distance to the light: texels widen linearly.</summary>
    private static float PointNormalOffset(SceneLighting lighting) =>
        lighting.ShadowNormalBias * 2 * (1 + 3f / Math.Max(16, lighting.PointShadowMapSize)) / Math.Max(16, lighting.PointShadowMapSize);
}
