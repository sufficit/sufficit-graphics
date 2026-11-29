using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.WebGpu;

internal sealed partial class FrameBuilder
{
    /// <summary>Most local (point and spot) lights in one frame; the globals hold only directional lights.</summary>
    internal const int MaxLocalLights = 4096;

    private readonly List<Node> _localLights = [];
    private readonly List<(Vector3 Center, float Radius)> _lightSpheres = [];
    private readonly LightClusters _clusters = new();
    private float[] _localLightWords = new float[16 * GlobalsLayout.Light];
    private float[] _sentLightWords = [];
    private int _sentLights = -1;

    /// <summary>Clusters of the last frame (for tests and diagnostics).</summary>
    internal LightClusters Clusters => _clusters;

    // Splits the visible lights: directional ones go to the globals (at most MaxLights), point and spot lights to the
    // clustered local list (at most MaxLocalLights), both in scene order.
    private void GatherLights(List<Node> global, List<Node> local)
    {
        global.Clear();
        local.Clear();
        foreach (var light in _lights)
        {
            if (!IsVisible(light)) continue;
            if (light.Light!.Kind == LightKind.Directional) { if (global.Count < MaxLights) global.Add(light); }
            else if (local.Count < MaxLocalLights) local.Add(light);
        }
    }

    /// <summary>
    /// Encodes the local lights (with their shadow slots) and builds their clusters for the camera. Returns how many
    /// lights and cluster words this packet carries: each section is sent only when it changed since the last packet (or
    /// when <paramref name="full"/> asks for everything), and the executor keeps its copy otherwise.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private (int Lights, int ClusterWords) PrepareLocalLights(Matrix4x4 view, Matrix4x4 projection, OrbitCamera camera, List<PointShadow> pointShadows,
        List<SpotShadow> spotShadows, bool full)
    {
        var local = _localLights;
        if (local.Count == 0)
        {
            // Nothing to cluster: the shader reads no list while the light count is 0. Send both sections again once
            // lights appear.
            _sentLights = -1;
            _clusters.Clear();
            return (0, 0);
        }
        var spheres = _lightSpheres;
        spheres.Clear();
        var size = local.Count * GlobalsLayout.Light;
        if (_localLightWords.Length < size) _localLightWords = new float[Math.Max(size, _localLightWords.Length * 2)];
        var words = _localLightWords.AsSpan(0, size);
        for (var i = 0; i < local.Count; i++)
        {
            var light = local[i].Light!;
            var world = World(local[i]);
            var position = world.Translation;
            var direction = Vector3.Normalize(Vector3.TransformNormal(-Vector3.UnitZ, world));
            var spot = SpotSlot(spotShadows, i);
            WriteLight(words.Slice(i * GlobalsLayout.Light, GlobalsLayout.Light), (int)light.Kind, position, direction, light.Range ?? 0,
                light.Color * light.Intensity, MathF.Cos(light.InnerConeAngle), MathF.Cos(light.OuterConeAngle),
                PointSlot(pointShadows, i), spot, spot > 0 ? spotShadows[spot - 1].TexelPerMetre : 0);
            var reach = PointReach(light);
            spheres.Add(light.Kind == LightKind.Spot ? SpotBounds(position, direction, reach, light.OuterConeAngle) : (position, reach));
        }
        _clusters.Build(view, projection.M11, projection.M22, camera.Near, camera.Far, spheres);
        var bits = MemoryMarshal.Cast<float, uint>(words);
        var lightsChanged = full || local.Count != _sentLights || !bits.SequenceEqual(MemoryMarshal.Cast<float, uint>(_sentLightWords.AsSpan(0, size)));
        if (lightsChanged)
        {
            if (_sentLightWords.Length < size) _sentLightWords = new float[_localLightWords.Length];
            words.CopyTo(_sentLightWords);
            _sentLights = local.Count;
        }
        return (lightsChanged ? local.Count : 0, _clusters.TakeChanged(full) ? _clusters.Length : 0);
    }

    // Writes the local light section (lights x 16 words) and the cluster section after it; returns the new offset.
    private int WriteLocalLights(Span<float> words, int offset, (int Lights, int ClusterWords) sent)
    {
        _localLightWords.AsSpan(0, sent.Lights * GlobalsLayout.Light).CopyTo(words[offset..]);
        offset += sent.Lights * GlobalsLayout.Light;
        if (sent.ClusterWords > 0) MemoryMarshal.Cast<uint, float>(_clusters.Data).CopyTo(words[offset..]);
        return offset + sent.ClusterWords;
    }

    // Cluster globals: grid size and local light count, then the slice mapping and whether this view uses the clusters
    // (the mirror pass has another view and loops over every local light).
    private void WriteClusterGlobals(Span<float> g, bool clustered)
    {
        Set(g, GlobalsLayout.ClusterParams, new Vector4(LightClusters.TilesX, LightClusters.TilesY, LightClusters.Slices, _localLights.Count));
        Set(g, GlobalsLayout.ClusterDepth, new Vector4(_clusters.Near, _clusters.SliceScale, clustered ? 1 : 0, 0));
    }
}
