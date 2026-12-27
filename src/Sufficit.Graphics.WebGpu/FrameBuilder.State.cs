using System.Runtime.InteropServices;

namespace Sufficit.Graphics.WebGpu;

internal sealed partial class FrameBuilder
{
    /// <summary>
    /// The executor culls large instance sets on the GPU (<see cref="GpuInstanceSets"/>); set before the first frame. False
    /// keeps every instance on the CPU path.
    /// </summary>
    internal bool GpuCulling { get => _gpu.Enabled; set => _gpu.Enabled = value; }

    /// <summary>Instance count from which an automatic node is culled on the GPU (<see cref="GpuInstanceSets.Threshold"/>).</summary>
    internal int GpuCullingThreshold { get => _gpu.Threshold; set => _gpu.Threshold = value; }

    /// <summary>The GPU-culled sets (for stats and tests).</summary>
    internal GpuInstanceSets CulledSets => _gpu;

    /// <summary>Smoothed C# time of the packet build, by stage.</summary>
    internal FrameBuildTimings BuildTimings => _clock.Timings;

    /// <summary>Times the part tables were rebuilt because the scene's structure or materials changed.</summary>
    internal long Rebuilds { get; private set; }

    /// <summary>Total time of those rebuilds, in milliseconds.</summary>
    internal double RebuildMs { get; private set; }

    /// <summary>Instances drawn in the last frame (after culling).</summary>
    internal int LastInstances { get; private set; }

    /// <summary>Draw calls of the last frame, counted as the executors do: main, shadow, reflection, water and tint draws.</summary>
    internal int LastDraws { get; private set; }

    /// <summary>Object slots the executor's object buffer holds (see <see cref="GpuMemoryEstimator"/>).</summary>
    internal int SlotCapacity => _slots.Capacity;

    /// <summary>Ask the executor to time every render pass (header word 38); it does so only when its device has timestamp queries.</summary>
    internal bool GpuTiming { get; set; }

    /// <summary>
    /// The renderer's quality choices (<see cref="RenderQualityDecision"/>): bloom levels, the cascade cap and what an
    /// automatic ambient occlusion quality means. Null: the desktop defaults.
    /// </summary>
    internal RenderQuality? Quality { get; set; }

    /// <summary>
    /// The size the scene renders at this frame (dynamic resolution, header words 43 and 44), or (0, 0) for the canvas
    /// size. The output pass scales it up to the canvas.
    /// </summary>
    internal (int Width, int Height) RenderSize { get; set; }

    /// <summary>
    /// The canvas backing store's scale against its full pixel ratio that C# asks for (dynamic resolution, header word 45 in
    /// thousandths; 1 or more: the full ratio, written as 0). The executor applies it when it next sizes the canvas.
    /// </summary>
    internal float CanvasScale { get; set; } = 1;

    /// <summary>Resolution divisor of the last frame's ambient occlusion target (0: the frame had no occlusion pass).</summary>
    internal uint OcclusionScale { get; private set; }

    /// <summary>Resolution divisor of the last frame's fog pass (0: none).</summary>
    internal uint FogScale { get; private set; }

    /// <summary>
    /// Shadow passes of the last frame that ran and those whose map layer was reused because nothing it shows changed
    /// (<see cref="SceneLighting.ShadowMapCaching"/>).
    /// </summary>
    internal ShadowPassCounts ShadowPasses => new(_shadowPasses.RenderedPasses, _shadowPasses.CachedPasses);

    /// <summary>Cascade passes of the last frame that wait for their turn although their casters changed (<see cref="RenderQuality.ShadowCascadeInterval"/>).</summary>
    internal int DeferredShadowPasses => _shadowPasses.DeferredPasses;

    /// <summary>The shadow map cache (for tests).</summary>
    internal ShadowCache CascadeCache => _shadowPasses.Cache;

    /// <summary>The cascade setup of the last frame: the view slices' bounding spheres (for tests).</summary>
    internal ShadowSetup CascadeSlices { get; private set; }

    /// <summary>Clusters of the last frame (for tests and diagnostics).</summary>
    internal LightClusters Clusters => _lights.Clusters;

    /// <summary>Cascade layers the executor holds (0: not allocated); their size is the renderer's shadow map size.</summary>
    internal int CascadeLayers => _residency.Cascades.Layers;

    /// <summary>Spot-light layers the executor holds and their size in texels (0 layers: not allocated).</summary>
    internal (int Layers, int Size) SpotTargets => (_residency.Spots.Layers, _residency.Spots.Size);

    /// <summary>Point-light face layers the executor holds and their size in texels (0 layers: not allocated).</summary>
    internal (int Layers, int Size) PointTargets => (_residency.Points.Layers, _residency.Points.Size);

    /// <summary>Transmissive tint layers the executor holds and their size in texels (0 layers: not allocated).</summary>
    internal (int Layers, int Size) TintTargets => (_residency.Tint.Layers, _residency.Tint.Size);

    /// <summary>Drops drawn for a rain intensity (0..1): up to 12,000 streaks around the camera.</summary>
    internal static uint RainDrops(float rain) => (uint)(Math.Clamp(rain, 0, 1) * 12000);

    /// <summary>
    /// The most point and spot lights shaded per pixel: the smaller of <see cref="SceneLighting.MaxLightsPerPixel"/> and the
    /// quality's <see cref="RenderQuality.MaxLightsPerPixel"/> that are set (0: no limit).
    /// </summary>
    internal static int LightsPerPixel(SceneLighting lighting, RenderQuality? quality)
    {
        var (scene, device) = (Math.Max(0, lighting.MaxLightsPerPixel), Math.Max(0, quality?.MaxLightsPerPixel ?? 0));
        return scene == 0 ? device : device == 0 ? scene : Math.Min(scene, device);
    }

    // The packet buffer as zeroed 32-bit words; it doubles when a frame needs more.
    private Span<float> Packet(int words)
    {
        var bytes = words * sizeof(float);
        if (_packet.Length < bytes) _packet = new byte[Math.Max(bytes, _packet.Length * 2)];
        var span = MemoryMarshal.Cast<byte, float>(_packet.AsSpan(0, bytes));
        span.Clear();
        return span;
    }
}
