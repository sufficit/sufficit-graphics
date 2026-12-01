using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Sufficit.Graphics.Geometry;
using static Sufficit.Graphics.WebGpu.PacketWords;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// The lights of the frame: directional lights for the globals, local (point and spot) lights encoded with their shadow
/// slots, and their clusters for the camera. Each local section is resent only when it changed.
/// </summary>
internal sealed class FrameLights(FrameScene scene)
{
    /// <summary>Most directional lights in the globals.</summary>
    internal const int MaxLights = 8;

    /// <summary>Most local (point and spot) lights in one frame; the globals hold only directional lights.</summary>
    internal const int MaxLocalLights = 4096;

    private readonly List<(Vector3 Center, float Radius)> _lightSpheres = [];
    private readonly List<ClusterLight> _lightSources = [];
    private float[] _localLightWords = new float[16 * GlobalsLayout.Light];
    private float[] _sentLightWords = [];
    private int _sentLights = -1;

    /// <summary>Visible directional lights this frame (at most <see cref="MaxLights"/>), in scene order.</summary>
    internal List<Node> Directional { get; } = [];

    /// <summary>Visible point and spot lights this frame (at most <see cref="MaxLocalLights"/>), in scene order.</summary>
    internal List<Node> Local { get; } = [];

    /// <summary>Clusters of the last frame (for tests and diagnostics).</summary>
    internal LightClusters Clusters { get; } = new();

    /// <summary>Splits the visible lights: directional ones go to the globals, point and spot lights to the clustered local list.</summary>
    internal void Gather()
    {
        var (global, local) = (Directional, Local);
        global.Clear();
        local.Clear();
        foreach (var light in scene.Lights)
        {
            if (!FrameScene.IsVisible(light)) continue;
            if (light.Light!.Kind == LightKind.Directional) { if (global.Count < MaxLights) global.Add(light); }
            else if (local.Count < MaxLocalLights) local.Add(light);
        }
    }

    /// <summary>
    /// Encodes the local lights (with their shadow slots) and builds their clusters for the camera. Returns how many
    /// lights and cluster words this packet carries: each section is sent only when it changed since the last packet (or
    /// when <paramref name="full"/> asks for everything), and the executor keeps its copy otherwise. A cluster lists at most
    /// <paramref name="maxPerPixel"/> lights, the most significant (0: no limit; see <see cref="LightClusters.Build"/>).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal (int Lights, int ClusterWords) Prepare(Matrix4x4 view, Matrix4x4 projection, OrbitCamera camera, List<PointShadow> pointShadows,
        List<SpotShadow> spotShadows, bool full, int maxPerPixel = 0)
    {
        var local = Local;
        if (local.Count == 0)
        {
            // Nothing to cluster: the shader reads no list while the light count is 0. Send both sections again once
            // lights appear.
            _sentLights = -1;
            Clusters.Clear();
            return (0, 0);
        }
        var (spheres, sources) = (_lightSpheres, _lightSources);
        spheres.Clear();
        sources.Clear();
        var size = local.Count * GlobalsLayout.Light;
        if (_localLightWords.Length < size) _localLightWords = new float[Math.Max(size, _localLightWords.Length * 2)];
        var words = _localLightWords.AsSpan(0, size);
        for (var i = 0; i < local.Count; i++)
        {
            var light = local[i].Light!;
            var world = scene.World(local[i]);
            var position = world.Translation;
            var direction = Vector3.Normalize(Vector3.TransformNormal(-Vector3.UnitZ, world));
            var spot = SpotShadowPlanner.SpotSlot(spotShadows, i);
            GlobalsWriter.WriteLight(words.Slice(i * GlobalsLayout.Light, GlobalsLayout.Light), (int)light.Kind, position, direction, light.Range ?? 0,
                light.Color * light.Intensity, MathF.Cos(light.InnerConeAngle), MathF.Cos(light.OuterConeAngle),
                PointShadowPlanner.PointSlot(pointShadows, i), spot, spot > 0 ? spotShadows[spot - 1].TexelPerMetre : 0);
            var reach = PointShadowPlanner.PointReach(light);
            spheres.Add(light.Kind == LightKind.Spot ? SpotShadowPlanner.SpotBounds(position, direction, reach, light.OuterConeAngle) : (position, reach));
            var spotLight = light.Kind == LightKind.Spot;
            sources.Add(new ClusterLight(position, direction, Math.Max(light.Color.X, Math.Max(light.Color.Y, light.Color.Z)) * light.Intensity,
                light.Range ?? 0, spotLight ? MathF.Cos(light.InnerConeAngle) : -1, spotLight ? MathF.Cos(light.OuterConeAngle) : -1));
        }
        Clusters.Build(view, projection.M11, projection.M22, camera.Near, camera.Far, spheres, sources,
            maxPerPixel > 0 ? maxPerPixel : LightClusters.MaxPerCluster);
        var bits = MemoryMarshal.Cast<float, uint>(words);
        var lightsChanged = full || local.Count != _sentLights || !bits.SequenceEqual(MemoryMarshal.Cast<float, uint>(_sentLightWords.AsSpan(0, size)));
        if (lightsChanged)
        {
            if (_sentLightWords.Length < size) _sentLightWords = new float[_localLightWords.Length];
            words.CopyTo(_sentLightWords);
            _sentLights = local.Count;
        }
        return (lightsChanged ? local.Count : 0, Clusters.TakeChanged(full) ? Clusters.Length : 0);
    }

    /// <summary>Writes the local light section (lights x 16 words) and the cluster section after it; returns the new offset.</summary>
    internal int Write(Span<float> words, int offset, (int Lights, int ClusterWords) sent)
    {
        _localLightWords.AsSpan(0, sent.Lights * GlobalsLayout.Light).CopyTo(words[offset..]);
        offset += sent.Lights * GlobalsLayout.Light;
        if (sent.ClusterWords > 0) MemoryMarshal.Cast<uint, float>(Clusters.Data).CopyTo(words[offset..]);
        return offset + sent.ClusterWords;
    }

    /// <summary>
    /// Cluster globals: grid size and local light count, then the slice mapping and whether this view uses the clusters
    /// (the mirror pass has another view and loops over every local light).
    /// </summary>
    internal void WriteClusterGlobals(Span<float> g, bool clustered)
    {
        Set(g, GlobalsLayout.ClusterParams, new Vector4(LightClusters.TilesX, LightClusters.TilesY, LightClusters.Slices, Local.Count));
        Set(g, GlobalsLayout.ClusterDepth, new Vector4(Clusters.Near, Clusters.SliceScale, clustered ? 1 : 0, 0));
    }
}
