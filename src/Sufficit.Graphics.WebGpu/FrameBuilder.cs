using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Encodes one frame as a binary packet read by the JS executor: header, globals (camera, lights, shadow, IBL),
/// per-instance objects, joint matrices, morph weights, the main draw list and the shadow draw list.
/// C# culls against the camera and light frusta and batches identical draws into instanced draws:
/// opaque batches first (sorted for state changes), then blended draws back to front.
/// </summary>
internal sealed partial class FrameBuilder
{
    internal const int HeaderWords = 30, ObjectWords = 44, DrawWords = 5, ShadowDrawWords = 5, MaxLights = 8;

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
    private readonly Scene _scene;
    private readonly Scene _source;
    private readonly GpuResources _resources;
    private List<Node> _meshNodes = [];
    private readonly Dictionary<MeshPrimitive, BoundingBox> _localBounds = new(ReferenceEqualityComparer.Instance);

    /// <param name="scene">Scene as drawn (may add helper nodes such as the ground).</param>
    /// <param name="resources">GPU ids.</param>
    /// <param name="source">Scene that owns weather and water (defaults to <paramref name="scene"/>).</param>
    internal FrameBuilder(Scene scene, GpuResources resources, Scene? source = null)
    {
        (_scene, _resources, _source) = (scene, resources, source ?? scene);
        _mirroredRoots = _source.Nodes.Count;
    }

    private List<Node> _lights = [];
    private readonly SlotStore _slots = new();

    /// <summary>Instances drawn in the last frame (after culling).</summary>
    internal int LastInstances { get; private set; }

    /// <param name="camera">Camera.</param>
    /// <param name="aspect">Viewport aspect ratio.</param>
    /// <param name="lighting">Lighting.</param>
    /// <param name="full">Resend every object slot (the executor lost or reallocated its copy).</param>
    // Hot per-frame loops: compile fully optimized up front (no tiering/OSR, see Collect).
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
        UpdateWorld();
        var view = camera.View;
        var projection = camera.ReversedProjection(aspect);
        var viewProj = view * projection;
        var cameraFrustum = Frustum.FromMatrix(viewProj);
        var (lights, joints, weights, instances, draws, shadowDraws, shadowCounts, passMatrices) =
            (_visibleLights, _joints, _weights, _instances, _draws, _shadowDraws, _shadowCounts, _passMatrices);
        lights.Clear(); joints.Clear(); weights.Clear(); instances.Clear(); draws.Clear(); shadowDraws.Clear(); shadowCounts.Clear(); passMatrices.Clear();
        foreach (var light in _lights)
            if (lights.Count < MaxLights && IsVisible(light)) lights.Add(light);
        var items = Collect(view, joints, out var sceneBounds);
        var shadow = PrepareShadow(lighting, lights, sceneBounds, camera, aspect);
        var spotShadows = PrepareSpotShadows(lighting, lights, cameraFrustum, camera.Position);
        var pointShadows = PreparePointShadows(lighting, lights, cameraFrustum, camera.Position);
        WriteSlots(items, weights);

        // Opaque: cull, then batch equal draws into instanced draws.
        AddOpaqueBatches(items, cameraFrustum, instances, draws);
        var opaqueDraws = draws.Count / DrawWords;
        // Blended: one draw per item, farthest first (view space looks down -Z).
        // Equal depths keep slot order, so the packet stays deterministic.
        var (blended, transmissive) = (_sorted, false);
        blended.Clear();
        foreach (var item in items)
        {
            if (!item.Blend) continue;
            transmissive |= item.Primitive.Material?.TransmissionFactor > 0;
            if (cameraFrustum.Intersects(item.Bounds)) blended.Add(item);
        }
        blended.Sort(static (a, b) => a.Depth != b.Depth ? a.Depth.CompareTo(b.Depth) : a.Slot - b.Slot);
        foreach (var item in blended)
        {
            var first = (uint)instances.Count;
            instances.Add((uint)item.Slot);
            AddDraw(draws, (uint)item.Pipeline, (uint)item.Mesh, (uint)item.Material, first, 1);
        }
        // Shadow passes: one per cascade, one per spot light, then six per point light. Casters are culled by the pass
        // frustum and batched by (masked material, mesh); alpha-masked casters keep their material so the shadow pipeline
        // can cut their silhouettes. A point light's own fixture does not cast.
        if (shadow.Enabled)
            foreach (var matrix in shadow.Matrices)
            {
                shadowCounts.Add(AddShadowPass(items, matrix, null, instances, shadowDraws));
                passMatrices.Add(matrix);
            }
        var cascadePasses = shadowCounts.Count;
        foreach (var spot in spotShadows)
        {
            shadowCounts.Add(AddShadowPass(items, spot.Matrix, null, instances, shadowDraws));
            passMatrices.Add(spot.Matrix);
        }
        var spotPasses = spotShadows.Count;
        foreach (var point in pointShadows)
            foreach (var matrix in point.Faces)
            {
                shadowCounts.Add(AddShadowPass(items, matrix, point, instances, shadowDraws));
                passMatrices.Add(matrix);
            }
        var water = CollectWater(cameraFrustum);
        var reflection = PrepareReflection(water, view, projection, camera.Position, items, instances);
        // After a structure change, slots of (node, primitive) pairs that are gone return to the free list.
        if (_sweepSlots) { _slots.Sweep(); _sweepSlots = false; }
        _slots.NextFrame();
        if (full) _slots.MarkAll();
        var runs = _slots.TakeDirtyRuns();
        var (objectCount, drawn) = (0, 0);
        foreach (var run in runs) objectCount += run.Count;
        for (var d = 0; d < draws.Count; d += DrawWords) drawn += (int)draws[d + 4];
        LastInstances = drawn;
        var reflectionGlobals = reflection.Enabled ? GlobalWords : 0;
        var words = Packet(HeaderWords + GlobalWords + reflectionGlobals + passMatrices.Count * 16 + shadowCounts.Count + runs.Count * 2 + objectCount * ObjectWords + joints.Count * 16
            + weights.Count + instances.Count + draws.Count + shadowDraws.Count + reflection.Draws.Count + water.Count * WaterBlock.Words);
        // Self-describing header: 0 header size, 1 draws, 2 updated objects, 3 joints, 4 weights, 5 shadow draws,
        // 6 globals size, 7 instances drawn, 8 object size, 9 draw size, 10 shadow draw size, 11 reflection draws,
        // 12 water surfaces, 13 water block size, 14 opaque draws (the rest are blended), 15 reflection globals present,
        // 16 rain drops, 17 object update runs, 18 object slot capacity, 19 instance indices, 20 opaque scene copy needed,
        // 21 cascade shadow passes, 22 bloom mip levels (0 disables bloom), 23 point-shadow face passes (six per light, after
        // the spot passes), 24 point-shadow face size in texels, 25 point-shadow layer capacity (six per budgeted light, at
        // least one), 26 cascade layer capacity, 27 spot-shadow passes (after the cascades), 28 spot-shadow map size in
        // texels, 29 spot-shadow layer capacity (the budget, at least one). Every shadow pass has a 16-word matrix after the
        // globals, a draw count after the main draws and its draws in the shadow draw list; pass i < [21] renders cascade
        // layer i, the next [27] render spot layer i - [21], the others point-shadow layer i - [21] - [27].
        SetWords(words, 0, HeaderWords, (uint)(draws.Count / DrawWords), (uint)objectCount, (uint)joints.Count, (uint)weights.Count,
            (uint)(shadowDraws.Count / ShadowDrawWords), (uint)GlobalWords, (uint)LastInstances, ObjectWords, DrawWords, ShadowDrawWords,
            (uint)(reflection.Draws.Count / DrawWords), (uint)water.Count, WaterBlock.Words, (uint)opaqueDraws, reflection.Enabled ? 1u : 0u,
            RainDrops(_source.Weather.Rain), (uint)runs.Count, (uint)_slots.Capacity, (uint)instances.Count,
            water.Count > 0 || transmissive ? 1u : 0u, (uint)cascadePasses, lighting.Bloom > 0 ? 6u : 0u,
            (uint)(shadowCounts.Count - cascadePasses - spotPasses), (uint)Math.Max(16, lighting.PointShadowMapSize),
            (uint)Math.Max(1, Math.Clamp(lighting.PointShadows, 0, MaxPointShadows) * 6), MaxCascades, (uint)spotPasses,
            (uint)Math.Max(16, lighting.SpotShadowMapSize), (uint)Math.Max(1, Math.Clamp(lighting.SpotShadows, 0, MaxSpotShadows)));
        // The cascade shadow lookup is on when any cascade drew a caster.
        var shadowsDrawn = false;
        for (var pass = 0; pass < cascadePasses; pass++) shadowsDrawn |= shadowCounts[pass] > 0;
        WriteGlobals(words.Slice(HeaderWords, GlobalWords), viewProj, camera.Position, lighting, lights, shadow, shadowsDrawn, pointShadows, spotShadows);
        var offset = HeaderWords + GlobalWords;
        if (reflection.Enabled)
        {
            var mirrored = words.Slice(offset, GlobalWords);
            WriteGlobals(mirrored, reflection.ViewProj, reflection.Eye, lighting, lights, shadow, shadowsDrawn, pointShadows, spotShadows);
            // Keep only what is above the water (a few centimetres of overlap hide the seam at the shore).
            Set(mirrored, GlobalsLayout.ClipPlane, new Vector4(0, 1, 0, -reflection.Level + .05f));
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
        foreach (var value in instances) words[offset++] = BitConverter.UInt32BitsToSingle(value);
        foreach (var value in draws) words[offset++] = BitConverter.UInt32BitsToSingle(value);
        foreach (var value in shadowCounts) words[offset++] = BitConverter.UInt32BitsToSingle(value);
        foreach (var value in shadowDraws) words[offset++] = BitConverter.UInt32BitsToSingle(value);
        foreach (var value in reflection.Draws) words[offset++] = BitConverter.UInt32BitsToSingle(value);
        foreach (var (surface, objectIndex) in water)
        {
            WaterBlock.Write(words.Slice(offset, WaterBlock.Words), surface, _resources.WaterMeshes[surface], objectIndex);
            offset += WaterBlock.Words;
        }
        return new ArraySegment<byte>(_packet, 0, words.Length * sizeof(float));
    }

    /// <summary>Drops drawn for a rain intensity (0..1): up to 12,000 streaks around the camera.</summary>
    internal static uint RainDrops(float rain) => (uint)(Math.Clamp(rain, 0, 1) * 12000);

    // Appends one shadow pass's casters (culled by its frustum, batched by masked material and mesh) and returns its draw count.
    private uint AddShadowPass(List<Item> items, Matrix4x4 matrix, PointShadow? point, List<uint> instances, List<uint> shadowDraws)
    {
        var frustum = Frustum.FromMatrix(matrix);
        var casters = _sorted;
        casters.Clear();
        foreach (var item in items)
            if (!item.Blend && CastsShadow(item.Node, item.Primitive) && frustum.Intersects(item.Bounds) && (point is null || !IsFixture(item, point)))
                casters.Add(item);
        casters.Sort(static (a, b) => ShadowKey(a) != ShadowKey(b) ? ShadowKey(a) - ShadowKey(b) : a.Mesh - b.Mesh);
        var before = shadowDraws.Count;
        foreach (var (start, count) in Runs(casters, static (a, b) => ShadowKey(a) == ShadowKey(b) && a.Mesh == b.Mesh))
        {
            var first = AddInstances(casters, start, count, instances);
            var masked = ShadowKey(casters[start]) >= 0;
            AddDraw(shadowDraws, masked ? 1u : 0u, (uint)casters[start].Mesh, (uint)Math.Max(0, ShadowKey(casters[start])), first, (uint)count);
        }
        return (uint)((shadowDraws.Count - before) / ShadowDrawWords);
    }

    // Sorts the opaque items inside the frustum by (pipeline, material, mesh) and emits one instanced draw per run.
    private void AddOpaqueBatches(List<Item> items, Frustum frustum, List<uint> instances, List<uint> draws)
    {
        var opaque = _sorted;
        opaque.Clear();
        foreach (var item in items) if (!item.Blend && frustum.Intersects(item.Bounds)) opaque.Add(item);
        opaque.Sort(static (a, b) => a.Pipeline != b.Pipeline ? a.Pipeline - b.Pipeline : a.Material != b.Material ? a.Material - b.Material : a.Mesh - b.Mesh);
        foreach (var (start, count) in Runs(opaque, static (a, b) => a.Pipeline == b.Pipeline && a.Material == b.Material && a.Mesh == b.Mesh))
        {
            var key = opaque[start];
            var first = AddInstances(opaque, start, count, instances);
            AddDraw(draws, (uint)key.Pipeline, (uint)key.Mesh, (uint)key.Material, first, (uint)count);
        }
    }

    // Hot per-frame loops: compile fully optimized up front (no tiering/OSR, see Collect).
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private List<Item> Collect(Matrix4x4 view, List<Matrix4x4> joints, out BoundingBox sceneBounds)
    {
        var items = _items;
        items.Clear();
        _pooled = 0;
        var casterBounds = BoundingBox.Empty;
        foreach (var node in _meshNodes)
        {
            if (!IsVisible(node)) continue;
            var model = World(node);
            var inverse = Inverse(node);
            var normal = Matrix4x4.Transpose(inverse);
            var skinned = node.Skin is { Joints.Count: > 0 };
            var jointOffset = (uint)joints.Count;
            if (skinned)
                for (var j = 0; j < node.Skin!.Joints.Count; j++) joints.Add(node.Skin.InverseBind(j) * World(node.Skin.Joints[j]) * inverse);
            var nodeBounds = skinned ? SkinnedBounds(node) : default;
            var depth = Vector3.Transform(model.Translation, view).Z;
            foreach (var primitive in node.Mesh!.Primitives)
            {
                if (primitive.VertexCount == 0) continue;
                // Keep the temporary in a local: calling Transform on the returned struct directly crashed .NET 10
                // tier-1 code compiled through on-stack replacement (Release, AccessViolationException).
                var local = LocalBounds(primitive);
                var bounds = skinned ? nodeBounds : local.Transform(model);
                if (CastsShadow(node, primitive)) casterBounds = casterBounds.Include(bounds);
                items.Add(Rent().Set(node, primitive, model, normal, jointOffset, skinned, bounds, depth,
                    _resources.PipelineId(primitive.Material, primitive.Topology), _resources.MeshId(primitive),
                    _resources.MaterialId(primitive.Material), primitive.Material?.AlphaMode == AlphaMode.Blend || primitive.Material?.TransmissionFactor > 0));
            }
        }
        sceneBounds = casterBounds;
        AssignWind(items);
        return items;
    }

    // Builds every item's entry in its persistent slot; weights are rebuilt per frame in item order (stable offsets).
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void WriteSlots(List<Item> items, List<float> weights)
    {
        Span<float> entry = stackalloc float[ObjectWords];
        foreach (var item in items)
        {
            item.Slot = _slots.Slot(item.Node, item.Primitive);
            var morphOffset = _resources.MorphOffset(item.Primitive);
            var targets = morphOffset >= 0 ? item.Primitive.Targets.Count : 0;
            var nodeWeights = item.Node.MorphWeights ?? item.Node.Mesh!.MorphWeights;
            var weightOffset = (uint)weights.Count;
            for (var t = 0; t < targets; t++) weights.Add(t < nodeWeights.Length ? nodeWeights[t] : 0);
            entry.Clear();
            Write(entry[..16], item.Model);
            Write(entry.Slice(16, 16), item.Normal);
            SetWords(entry, 32, item.JointOffset, item.Skinned ? 1u : 0u, (uint)Math.Max(0, morphOffset), (uint)targets,
                (uint)item.Primitive.VertexCount, weightOffset, 0, 0);
            (entry[40], entry[41], entry[42], entry[43]) = (item.Wind.X, item.Wind.Y, item.Wind.Z, item.Wind.W);
            _slots.Set(item.Slot, entry);
        }
    }

    // Appends the slots of a run of items to the instance index list and returns the first index (the draw's firstInstance).
    private static uint AddInstances(List<Item> sorted, int start, int count, List<uint> instances)
    {
        var first = (uint)instances.Count;
        for (var i = start; i < start + count; i++) instances.Add((uint)sorted[i].Slot);
        return first;
    }

    // Plants bend as one: every item of the same root shares the root's base height, total height and strongest response.
    private void AssignWind(List<Item> items)
    {
        var plants = _plants;
        plants.Clear();
        foreach (var item in items)
        {
            var response = item.Primitive.Material?.WindResponse ?? 0;
            if (response <= 0) continue;
            var root = item.Node;
            while (root.Parent is not null) root = root.Parent;
            var top = item.Bounds.Max.Y;
            plants[root] = plants.TryGetValue(root, out var p)
                ? (Math.Min(p.Base, item.Bounds.Min.Y), Math.Max(p.Top, top), Math.Max(p.Response, response))
                : (item.Bounds.Min.Y, top, response);
        }
        if (plants.Count == 0) return;
        foreach (var item in items)
        {
            var root = item.Node;
            while (root.Parent is not null) root = root.Parent;
            if (plants.TryGetValue(root, out var plant))
                item.Wind = new Vector4(plant.Response, plant.Base, Math.Max(.01f, plant.Top - plant.Base), item.Primitive.Material?.WindResponse ?? 0);
        }
    }

    // Consecutive runs of items that compare equal.
    private List<(int Start, int Count)> Runs(List<Item> sorted, Func<Item, Item, bool> same)
    {
        var runs = _runs;
        runs.Clear();
        for (var i = 0; i < sorted.Count;)
        {
            var j = i + 1;
            while (j < sorted.Count && same(sorted[i], sorted[j])) j++;
            runs.Add((i, j - i));
            i = j;
        }
        return runs;
    }

    private BoundingBox LocalBounds(MeshPrimitive primitive)
    {
        if (!_localBounds.TryGetValue(primitive, out var box))
        {
            // Morph targets can move vertices: include the fully weighted deltas.
            box = primitive.Bounds;
            foreach (var target in primitive.Targets)
                if (target.Positions is { } deltas)
                    for (var v = 0; v < Math.Min(deltas.Length, primitive.VertexCount); v++) box = box.Include(primitive.Positions[v] + deltas[v]);
            _localBounds[primitive] = box;
        }
        return box;
    }

    // Material id for alpha-masked casters (their silhouette is cut in the shadow pass), -1 for solid ones.
    private static int ShadowKey(Item item) => item.Primitive.Material?.AlphaMode == AlphaMode.Mask ? item.Material : -1;

    // Only filled triangles cast shadows; the helper ground plane only receives them.
    private static bool CastsShadow(Node node, MeshPrimitive primitive) =>
        node.Name != "sg:ground" && primitive.Topology is PrimitiveTopology.Triangles or PrimitiveTopology.TriangleStrip or PrimitiveTopology.TriangleFan;

    private static bool IsVisible(Node node)
    {
        for (var n = node; n is not null; n = n.Parent) if (!n.Visible) return false;
        return true;
    }
}
