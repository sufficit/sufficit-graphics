using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Sufficit.Graphics.Geometry;
using static Sufficit.Graphics.WebGpu.PacketWords;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Encodes one frame as a binary packet read by the executors: header, globals (camera, lights, shadow, IBL),
/// per-instance objects, joint matrices, morph weights, the main draw list and the shadow draw list. It orchestrates the
/// frame and owns the packet layout; each responsibility lives in its own type: <see cref="FrameScene"/> (sync and world
/// matrices), <see cref="PartTable"/> and <see cref="ObjectSlots"/> (draw items and their persistent slots),
/// <see cref="PartCollector"/> (posing), <see cref="DrawBatcher"/> (culling and batching), <see cref="FrameLights"/>
/// (lights and clusters), <see cref="CascadeShadows"/>, <see cref="SpotShadowPlanner"/>, <see cref="PointShadowPlanner"/>,
/// <see cref="ShadowPasses"/>, <see cref="TintPasses"/> and <see cref="ShadowResidency"/> (shadows),
/// <see cref="WaterPasses"/> (water and the mirror) and <see cref="GlobalsWriter"/> (globals).
/// </summary>
internal sealed class FrameBuilder
{
    internal const int HeaderWords = 46, ObjectWords = 44, DrawWords = 5, ShadowDrawWords = 5;

    /// <inheritdoc cref="FrameLights.MaxLights" />
    internal const int MaxLights = FrameLights.MaxLights;

    /// <inheritdoc cref="FrameLights.MaxLocalLights" />
    internal const int MaxLocalLights = FrameLights.MaxLocalLights;

    /// <inheritdoc cref="CascadeShadows.MaxCascades" />
    internal const int MaxCascades = CascadeShadows.MaxCascades;

    /// <summary>Most spot lights with shadows in one frame (one layer each).</summary>
    internal const int MaxSpotShadows = SpotShadowPlanner.MaxSpotShadows;

    /// <summary>Most point lights with cube shadows in one frame (six layers each).</summary>
    internal const int MaxPointShadows = PointShadowPlanner.MaxPointShadows;

    /// <inheritdoc cref="ShadowResidency.ReleaseFrames" />
    internal const int ShadowReleaseFrames = ShadowResidency.ReleaseFrames;

    /// <inheritdoc cref="TintPasses.PassWords" />
    internal const int TintPassWords = TintPasses.PassWords, TintTableWords = TintPasses.TableWords, TintSizeWord = TintPasses.SizeWord;

    /// <inheritdoc cref="TintPasses.SpotSlot" />
    internal const int TintSpotSlot = TintPasses.SpotSlot, TintPointSlot = TintPasses.PointSlot;

    /// <summary>Colour format of the tint layers (the executors copy its texels into a buffer that the scene shader unpacks as rgba8).</summary>
    internal const string TintShadowFormat = "rgba8unorm";

    /// <summary>Size of the globals block in words (see <see cref="GlobalsLayout"/>).</summary>
    internal static int GlobalWords => GlobalsLayout.Words;

    /// <summary>
    /// Main depth buffer: reverse-Z (near 1, far 0) in 32-bit float, cleared to 0 and tested with "greater". The executor
    /// receives these at creation and uses them for every pass that tests scene depth (main, water, rain, mirror).
    /// </summary>
    internal const string DepthFormat = "depth32float", DepthCompare = "greater";

    /// <summary>Depth clear value matching <see cref="DepthCompare"/> (the far plane).</summary>
    internal const float DepthClear = 0;

    /// <summary>
    /// Shadow map formats: 16-bit cascades (four 2048 layers in 32 MB); 32-bit float for spot and point lights, whose
    /// perspective depth loses precision with distance in 16 bits.
    /// </summary>
    internal const string CascadeShadowFormat = "depth16unorm", LocalShadowFormat = "depth32float";

    /// <summary>
    /// Spot and point-light shadow biases, in texels at the receiver: constant and slope-scaled depth bias along the light
    /// ray, and the radius of the Poisson filter. The normal offset is <see cref="SceneLighting.ShadowNormalBias"/>.
    /// </summary>
    internal const float LocalShadowDepthBias = 1, LocalShadowSlopeBias = 1, LocalShadowFilterRadius = 1.5f;

    private readonly GpuResources _resources;
    private readonly FrameScene _scene;
    private readonly ObjectSlots _slots = new();
    private readonly PartTable _parts = new();
    private readonly PartCollector _collector;
    private readonly DrawBatcher _batcher;
    private readonly FrameLights _lights;
    private readonly GlobalsWriter _globals;
    private readonly CascadeShadows _cascades;
    private readonly SpotShadowPlanner _spotShadows;
    private readonly PointShadowPlanner _pointShadows;
    private readonly ShadowResidency _residency = new();
    private readonly TintPasses _tint;
    private readonly ShadowPasses _shadowPasses;
    private readonly WaterPasses _water;
    private readonly PassGraph _graph = new();
    // Per-frame working storage, kept between frames so steady frames allocate nothing. The builder is not reentrant.
    private readonly List<Matrix4x4> _joints = [];
    private readonly List<float> _weights = [];
    private readonly List<uint> _instances = [], _draws = [];
    private byte[] _packet = new byte[16384];
    private bool _synced, _sweepSlots;

    /// <param name="scene">Scene as drawn (may add helper nodes such as the ground).</param>
    /// <param name="resources">GPU ids.</param>
    /// <param name="source">Scene that owns weather and water (defaults to <paramref name="scene"/>).</param>
    internal FrameBuilder(Scene scene, GpuResources resources, Scene? source = null)
    {
        _resources = resources;
        _scene = new FrameScene(scene, source ?? scene);
        _collector = new PartCollector(_scene, _parts);
        _batcher = new DrawBatcher(_parts);
        _lights = new FrameLights(_scene);
        _globals = new GlobalsWriter(_scene, _lights);
        _cascades = new CascadeShadows(_scene);
        _spotShadows = new SpotShadowPlanner(_scene);
        _pointShadows = new PointShadowPlanner(_scene);
        _tint = new TintPasses(_batcher);
        _shadowPasses = new ShadowPasses(_batcher, _tint, _residency);
        _water = new WaterPasses(_scene.Source, resources, _slots, _batcher);
    }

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

    /// <summary>
    /// Shadow passes of the last frame that ran and those whose map layer was reused because nothing it shows changed
    /// (<see cref="SceneLighting.ShadowMapCaching"/>).
    /// </summary>
    internal ShadowPassCounts ShadowPasses => new(_shadowPasses.RenderedPasses, _shadowPasses.CachedPasses);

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
    /// Brings the builder and the resource registry up to date with the live scene: nodes, meshes, primitives, lights
    /// and materials added, removed or replaced since the last frame, and materials edited in place. The renderer calls
    /// it before uploading pending resources; <see cref="Build"/> calls it when nobody did. Geometry edited in place
    /// (the arrays of an existing primitive) is not detected: assign a new primitive instead.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal void Sync()
    {
        if (_synced) return;
        _synced = true;
        var structure = _scene.Refresh(out var reassigned);
        if (structure) _sweepSlots = true;
        // A reassigned material (a material variant, for example) keeps the flattened nodes, their slots and their
        // object entries: only the part table is rebuilt with the new material ids. An edited material can need another
        // pipeline (alpha mode, double sided) or new textures.
        if (_resources.RefreshMaterials() || structure || reassigned)
        {
            foreach (var node in _scene.MeshNodes)
                foreach (var primitive in node.Mesh!.Primitives) _resources.Include(primitive);
            // What nothing references any more is released, and its cached bounds with it.
            _resources.Collect(_scene.MeshNodes);
            _parts.Forget(_resources.ReleasedPrimitives);
            _parts.Rebuild(_scene, _resources, _slots);
            // Meshes, materials or slots may differ under the same ids: no shadow map layer can be trusted.
            _shadowPasses.Cache.Invalidate();
        }
    }

    /// <summary>Orthographic light projection fitted around the shadow casters in the current pose.</summary>
    internal Matrix4x4 ShadowMatrix(Vector3 direction, out float radius)
    {
        Sync();
        _synced = false;
        _scene.UpdateWorld();
        _collector.Collect(Matrix4x4.Identity, [], out var bounds);
        return CascadeShadows.FitMatrix(direction, bounds, out radius);
    }

    /// <param name="camera">Camera.</param>
    /// <param name="aspect">Viewport aspect ratio.</param>
    /// <param name="lighting">Lighting.</param>
    /// <param name="full">Resend every object slot (the executor lost or reallocated its copy).</param>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal byte[] Build(OrbitCamera camera, float aspect, SceneLighting lighting, bool full = false) =>
        BuildPacket(camera, aspect, lighting, full).ToArray();

    /// <summary>
    /// Builds the frame into a buffer owned by the builder and returns the used part. The bytes stay valid until the
    /// next call; steady frames allocate nothing (lists, draw items and the packet buffer are reused).
    /// </summary>
    /// <param name="camera">Camera.</param>
    /// <param name="aspect">Viewport aspect ratio.</param>
    /// <param name="lighting">Lighting.</param>
    /// <param name="full">Resend every object slot (the executor lost or reallocated its copy).</param>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal ArraySegment<byte> BuildPacket(OrbitCamera camera, float aspect, SceneLighting lighting, bool full = false)
    {
        Sync();
        _synced = false;
        _scene.UpdateWorld();
        var view = camera.View;
        var projection = camera.ReversedProjection(aspect);
        var viewProj = view * projection;
        var cameraFrustum = Frustum.FromMatrix(viewProj);
        var (joints, weights, instances, draws) = (_joints, _weights, _instances, _draws);
        joints.Clear(); weights.Clear(); instances.Clear(); draws.Clear();
        // Directional lights go to the globals; point and spot lights are clustered (and budgeted for shadows).
        _lights.Gather();
        var items = _collector.Collect(view, joints, out var sceneBounds);
        _cascades.MaxCount = Quality?.MaxShadowCascades ?? CascadeShadows.MaxCascades;
        var shadow = _cascades.Prepare(lighting, _lights.Directional, _lights.Local.Count, sceneBounds, camera, aspect);
        // Spot and point-light shadow budgets and map sizes, capped by the quality (the mobile local-shadow profile).
        var budget = LocalShadowBudget.Of(lighting, Quality);
        var spotShadows = _spotShadows.Prepare(budget, _lights.Local, cameraFrustum, camera.Position);
        var pointShadows = _pointShadows.Prepare(budget, _lights.Local, cameraFrustum, camera.Position);
        _slots.WriteItems(items, weights, _resources);

        // Opaque: cull, then batch equal draws into instanced draws. Blended: one draw per item, farthest first.
        _batcher.AddOpaqueBatches(items, cameraFrustum, instances, draws);
        var opaqueDraws = draws.Count / DrawWords;
        var transmissive = _batcher.AddBlended(items, cameraFrustum, instances, draws);
        // Shadow passes: one per cascade, one per spot light, then six per point light (with their tint layers).
        var shadows = _shadowPasses;
        // A packet that resends everything follows lost executor state (a dropped packet, a new device, a capture start).
        if (full) shadows.Cache.Invalidate();
        shadows.Cache.Begin(lighting.ShadowMapCaching, items, _slots, joints, weights, _scene.Source.Weather.Wind.Speed);
        shadows.Build(items, lighting, budget, shadow, spotShadows, pointShadows, instances);
        var local = _lights.Prepare(view, projection, camera, pointShadows, spotShadows, full, LightsPerPixel(lighting, Quality));
        var water = _water.Collect(cameraFrustum);
        var reflection = _water.PrepareReflection(water, view, projection, camera.Position, items, instances);
        // After a structure change, slots of (node, primitive) pairs that are gone return to the free list.
        if (_sweepSlots) { _slots.Sweep(); _sweepSlots = false; }
        _slots.NextFrame();
        if (full) _slots.MarkAll();
        var runs = _slots.TakeDirtyRuns();
        var objectCount = 0;
        foreach (var run in runs) objectCount += run.Count;
        LastInstances = DrawBatcher.InstancesDrawn(draws);
        var (shadowDraws, shadowCounts, passMatrices, tint, residency) = (shadows.Draws, shadows.Counts, shadows.Matrices, _tint, _residency);
        var split = water.Count > 0 || transmissive;
        var bloomMips = lighting.Bloom > 0 ? (uint)(Quality?.BloomMips ?? RenderQualityDecision.DesktopBloomMips) : 0u;
        var occlusion = OcclusionSettings.Of(lighting, Quality?.AmbientOcclusion ?? AmbientOcclusionQuality.High);
        OcclusionScale = occlusion.Scale;
        _graph.Build(shadows, tint, reflection.Enabled, reflection.Draws.Count / DrawWords, opaqueDraws, draws.Count / DrawWords, split, water.Count > 0,
            RainDrops(_scene.Source.Weather.Rain) > 0, bloomMips, occlusion.Scale);
        var reflectionGlobals = reflection.Enabled ? GlobalWords : 0;
        var words = Packet(HeaderWords + GlobalWords + reflectionGlobals + passMatrices.Count * 16 + shadowCounts.Count + runs.Count * 2 + objectCount * ObjectWords + joints.Count * 16
            + weights.Count + instances.Count + draws.Count + shadowDraws.Count + reflection.Draws.Count + water.Count * WaterBlock.Words
            + local.Lights * GlobalsLayout.Light + local.ClusterWords + tint.Words + _graph.Words);
        // Self-describing header: 0 header size, 1 draws, 2 updated objects, 3 joints, 4 weights, 5 shadow draws,
        // 6 globals size, 7 instances drawn, 8 object size, 9 draw size, 10 shadow draw size, 11 reflection draws,
        // 12 water surfaces, 13 water block size, 14 opaque draws (the rest are blended), 15 reflection globals present,
        // 16 rain drops, 17 object update runs, 18 object slot capacity, 19 instance indices, 20 opaque scene copy needed,
        // 21 cascade shadow passes, 22 bloom mip levels (0 disables bloom), 23 point-shadow face passes (six per light, after
        // the spot passes), 24 point-shadow face size in texels, 25 point-shadow layer capacity (six per budgeted light),
        // 26 cascade layer capacity, 27 spot-shadow passes (after the cascades), 28 spot-shadow map size in texels, 29
        // spot-shadow layer capacity (the budget), 30 local lights in this packet, 31 local light size, 32 cluster words in
        // this packet (grid, then light lists; see LightClusters), 33 tint layers (shadow passes with transmissive casters;
        // 0: no tint this frame), 34 tint layer size in texels, 35 tint draws, 36 tint pass entry
        // size, 37 tint table size, 38 GPU timing requested (1: time every render pass with timestamp queries when the device
        // has them; see GpuTimings), 39 pass graph entries, 40 pass graph entry size (see PassGraph), 41 scene shader features
        // (ShaderFeatures bits or-ed into the features constant of every scene pipeline; the executor compiles its scene
        // pipelines again when the word changes), 42 likely scene shader features (bits that may turn on soon, such as local
        // lights that are hidden now: the executor compiles the pipelines of [41] | [42] in the background, so turning
        // them on swaps pipelines instead of compiling them in that frame), 43 and 44 the render width and height in pixels
        // (dynamic resolution: the scene's targets have this size and the output pass scales it up to the canvas; 0 means
        // the canvas size), 45 the canvas scale in thousandths (dynamic resolution: the executor sizes the canvas backing
        // store at this fraction of its full pixel ratio, clamped at its minPixelRatio option, from the next frame on, and
        // reports the scale it applied with each frame; 0 means the full ratio). Every shadow pass has a 16-word matrix after the globals, a draw count after the main
        // draws and its draws in the shadow draw list; pass i < [21] renders cascade layer i, the next [27] render spot layer
        // i - [21], the others point-shadow layer i - [21] - [27]. The local lights and the clusters follow the water; each is
        // sent only when it changed (0: keep the copy). The tint section comes last, only when [33] > 0: one [36]-word entry
        // per shadow pass, the [37]-word table, then [35] tint draws (shadow draw size) in pass order. Shadow arrays are
        // allocated lazily (ShadowResidency): a capacity of 0 in [25], [26] or [29], or a tint size of 0 in [34], means
        // the array is not needed and the executor releases it and binds its 1x1 stand-in. The pass graph follows the tint
        // section (or the clusters when there is none): [39] entries of [40] words, the passes and copies in submission order.
        SetWords(words, 0, HeaderWords, (uint)(draws.Count / DrawWords), (uint)objectCount, (uint)joints.Count, (uint)weights.Count,
            (uint)(shadowDraws.Count / ShadowDrawWords), (uint)GlobalWords, (uint)LastInstances, ObjectWords, DrawWords, ShadowDrawWords,
            (uint)(reflection.Draws.Count / DrawWords), (uint)water.Count, WaterBlock.Words, (uint)opaqueDraws, reflection.Enabled ? 1u : 0u,
            RainDrops(_scene.Source.Weather.Rain), (uint)runs.Count, (uint)_slots.Capacity, (uint)instances.Count,
            split ? 1u : 0u, (uint)shadows.CascadePasses, bloomMips,
            (uint)shadows.PointPasses, (uint)budget.PointSize,
            (uint)residency.Points.Layers, (uint)residency.Cascades.Layers, (uint)shadows.SpotPasses,
            (uint)budget.SpotSize, (uint)residency.Spots.Layers,
            (uint)local.Lights, GlobalsLayout.Light, (uint)local.ClusterWords, (uint)tint.Layers, (uint)residency.Tint.Size,
            (uint)tint.Draws, TintPassWords, TintTableWords, GpuTiming ? 1u : 0u, (uint)_graph.Count, PassGraph.EntryWords,
            (uint)ShaderFeatureSet.OfScene(_lights.Local.Count, residency.Points.Layers > 0 || residency.Spots.Layers > 0, residency.Tint.Size > 0,
                lighting.DebugView), (uint)ShaderFeatureSet.Likely(_scene.Lights, budget), (uint)RenderSize.Width, (uint)RenderSize.Height,
            CanvasScale < 1 ? (uint)MathF.Round(Math.Max(CanvasScale, .001f) * 1000) : 0u);
        LastDraws = draws.Count / DrawWords + shadowDraws.Count / ShadowDrawWords + reflection.Draws.Count / DrawWords + water.Count + tint.Draws;
        var shadowsDrawn = shadows.CascadesDrawn;
        _globals.Write(words.Slice(HeaderWords, GlobalWords), viewProj, camera.Position, lighting, shadow, shadowsDrawn, pointShadows, spotShadows, occlusion, budget);
        var offset = HeaderWords + GlobalWords;
        if (reflection.Enabled)
        {
            var mirrored = words.Slice(offset, GlobalWords);
            _globals.Write(mirrored, reflection.ViewProj, reflection.Eye, lighting, shadow, shadowsDrawn, pointShadows, spotShadows, occlusion, budget);
            // Keep only what is above the water (a few centimetres of overlap hide the seam at the shore).
            Set(mirrored, GlobalsLayout.ClipPlane, new Vector4(0, 1, 0, -reflection.Level + .05f));
            _lights.WriteClusterGlobals(mirrored, clustered: false);
            offset += GlobalWords;
        }
        // One light projection per shadow pass (the passes share the main globals).
        foreach (var matrix in passMatrices) { Write(words.Slice(offset, 16), matrix); offset += 16; }
        // Object updates: runs of [start, count, count entries], only the slots whose content changed.
        foreach (var (start, count) in runs)
        {
            SetWords(words, offset, (uint)start, (uint)count);
            offset += 2;
            _slots.Entries(start, count).CopyTo(words[offset..]);
            offset += count * ObjectWords;
        }
        foreach (var joint in joints) { Write(words.Slice(offset, 16), joint); offset += 16; }
        CollectionsMarshal.AsSpan(weights).CopyTo(words[offset..]);
        offset += weights.Count;
        offset = Copy(instances, words, offset);
        offset = Copy(draws, words, offset);
        offset = Copy(shadowCounts, words, offset);
        offset = Copy(shadowDraws, words, offset);
        offset = Copy(reflection.Draws, words, offset);
        foreach (var (surface, objectIndex) in water)
        {
            WaterBlock.Write(words.Slice(offset, WaterBlock.Words), surface, _resources.WaterMeshes[surface], objectIndex);
            offset += WaterBlock.Words;
        }
        offset = _lights.Write(words, offset, local);
        offset = tint.Write(words, offset);
        _graph.Write(words, offset);
        return new ArraySegment<byte>(_packet, 0, words.Length * sizeof(float));
    }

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
