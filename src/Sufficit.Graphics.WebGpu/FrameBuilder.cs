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
    internal const int HeaderWords = 8, GlobalWords = 240, ObjectWords = 40, DrawWords = 5, ShadowDrawWords = 3, MaxLights = 8;
    private readonly Scene _scene;
    private readonly GpuResources _resources;
    private readonly List<Node> _meshNodes;
    private readonly Dictionary<MeshPrimitive, BoundingBox> _localBounds = new(ReferenceEqualityComparer.Instance);

    internal FrameBuilder(Scene scene, GpuResources resources)
    {
        (_scene, _resources) = (scene, resources);
        _meshNodes = scene.Traverse().Where(n => n.Mesh is not null).ToList();
        _lights = scene.Traverse().Where(n => n.Light is not null).ToList();
    }

    private readonly List<Node> _lights;
    private float[] _objectScratch = new float[ObjectWords * 64];

    /// <summary>Instances drawn in the last frame (after culling).</summary>
    internal int LastInstances { get; private set; }

    // Hot per-frame loops: compile fully optimized up front (no tiering/OSR, see Collect).
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal byte[] Build(OrbitCamera camera, float aspect, SceneLighting lighting)
    {
        UpdateWorld();
        var view = camera.View;
        var viewProj = view * camera.Projection(aspect);
        var cameraFrustum = Frustum.FromMatrix(viewProj);
        var lights = _lights.Where(IsVisible).Take(MaxLights).ToList();
        var joints = new List<Matrix4x4>();
        var items = Collect(view, joints, out var sceneBounds);
        var shadow = PrepareShadow(lighting, lights, sceneBounds);
        var shadowFrustum = shadow.Enabled ? Frustum.FromMatrix(shadow.Matrix) : default;
        var objects = new ObjectBuffer(_objectScratch);
        var weights = new List<float>();
        var draws = new List<uint>();
        var shadowDraws = new List<uint>();

        // Opaque: cull, then sort by (pipeline, material, mesh) so equal draws become one instanced draw.
        var opaque = new List<Item>(items.Count);
        foreach (var item in items) if (!item.Blend && cameraFrustum.Intersects(item.Bounds)) opaque.Add(item);
        opaque.Sort(static (a, b) => a.Pipeline != b.Pipeline ? a.Pipeline - b.Pipeline : a.Material != b.Material ? a.Material - b.Material : a.Mesh - b.Mesh);
        foreach (var (start, count) in Runs(opaque, static (a, b) => a.Pipeline == b.Pipeline && a.Material == b.Material && a.Mesh == b.Mesh))
        {
            var key = opaque[start];
            var first = AddObjects(opaque.GetRange(start, count), objects, weights);
            draws.AddRange([(uint)key.Pipeline, (uint)key.Mesh, (uint)key.Material, first, (uint)count]);
        }
        // Blended: one draw per item, farthest first (view space looks down -Z).
        foreach (var item in items.Where(i => i.Blend && cameraFrustum.Intersects(i.Bounds)).OrderBy(i => i.Depth))
        {
            var first = AddObjects([item], objects, weights);
            draws.AddRange([(uint)item.Pipeline, (uint)item.Mesh, (uint)item.Material, first, 1]);
        }
        // Shadow casters: their own culling against the light frustum, batched by mesh (one depth-only pipeline).
        if (shadow.Enabled)
        {
            var casters = new List<Item>(items.Count);
            foreach (var item in items) if (!item.Blend && CastsShadow(item.Node, item.Primitive) && shadowFrustum.Intersects(item.Bounds)) casters.Add(item);
            casters.Sort(static (a, b) => a.Mesh - b.Mesh);
            foreach (var (start, count) in Runs(casters, static (a, b) => a.Mesh == b.Mesh))
            {
                var first = AddObjects(casters.GetRange(start, count), objects, weights);
                shadowDraws.AddRange([(uint)casters[start].Mesh, first, (uint)count]);
            }
        }

        _objectScratch = objects.Storage;
        var objectCount = objects.Count / ObjectWords;
        LastInstances = Enumerable.Range(0, draws.Count / DrawWords).Sum(d => (int)draws[d * DrawWords + 4]);
        var words = new float[HeaderWords + GlobalWords + objects.Count + joints.Count * 16 + weights.Count + draws.Count + shadowDraws.Count];
        // Word 6 carries the globals size so the executor never hard-codes the layout; word 7 the instance count.
        SetWords(words, 0, 3, (uint)(draws.Count / DrawWords), (uint)objectCount, (uint)joints.Count, (uint)weights.Count,
            (uint)(shadowDraws.Count / ShadowDrawWords), GlobalWords, (uint)LastInstances);
        WriteGlobals(words.AsSpan(HeaderWords, GlobalWords), viewProj, camera.Position, lighting, lights, shadow, shadowDraws.Count > 0);
        var offset = HeaderWords + GlobalWords;
        Array.Copy(objects.Storage, 0, words, offset, objects.Count);
        offset += objects.Count;
        foreach (var joint in joints) { Write(words.AsSpan(offset, 16), joint); offset += 16; }
        weights.CopyTo(words, offset);
        offset += weights.Count;
        foreach (var value in draws) words[offset++] = BitConverter.UInt32BitsToSingle(value);
        foreach (var value in shadowDraws) words[offset++] = BitConverter.UInt32BitsToSingle(value);
        return MemoryMarshal.AsBytes(words.AsSpan()).ToArray();
    }

    // Hot per-frame loops: compile fully optimized up front (no tiering/OSR, see Collect).
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private List<Item> Collect(Matrix4x4 view, List<Matrix4x4> joints, out BoundingBox sceneBounds)
    {
        var items = new List<Item>(_meshNodes.Count);
        var casterBounds = BoundingBox.Empty;
        foreach (var node in _meshNodes)
        {
            if (!IsVisible(node)) continue;
            var model = World(node);
            Matrix4x4.Invert(model, out var inverse);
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
                items.Add(new Item(node, primitive, model, normal, jointOffset, skinned, bounds, depth,
                    _resources.PipelineId(primitive.Material, primitive.Topology), _resources.MeshId(primitive),
                    _resources.MaterialId(primitive.Material), primitive.Material?.AlphaMode == AlphaMode.Blend));
            }
        }
        sceneBounds = casterBounds;
        return items;
    }

    // Appends consecutive object entries (one per instance) and returns the first index.
    // Hot per-frame loops: compile fully optimized up front (no tiering/OSR, see Collect).
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private uint AddObjects(IEnumerable<Item> batch, ObjectBuffer objects, List<float> weights)
    {
        var first = (uint)(objects.Count / ObjectWords);
        foreach (var item in batch)
        {
            var morphOffset = _resources.MorphOffset(item.Primitive);
            var targets = morphOffset >= 0 ? item.Primitive.Targets.Count : 0;
            var nodeWeights = item.Node.MorphWeights ?? item.Node.Mesh!.MorphWeights;
            var weightOffset = (uint)weights.Count;
            for (var t = 0; t < targets; t++) weights.Add(t < nodeWeights.Length ? nodeWeights[t] : 0);
            var span = objects.Append();
            Write(span[..16], item.Model);
            Write(span.Slice(16, 16), item.Normal);
            SetWords(span, 32, item.JointOffset, item.Skinned ? 1u : 0u, (uint)Math.Max(0, morphOffset), (uint)targets,
                (uint)item.Primitive.VertexCount, weightOffset, 0, 0);
        }
        return first;
    }

    // Consecutive runs of items that compare equal.
    private static List<(int Start, int Count)> Runs(List<Item> sorted, Func<Item, Item, bool> same)
    {
        var runs = new List<(int, int)>();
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

    // Only filled triangles cast shadows; the helper ground plane only receives them.
    private static bool CastsShadow(Node node, MeshPrimitive primitive) =>
        node.Name != "sg:ground" && primitive.Topology is PrimitiveTopology.Triangles or PrimitiveTopology.TriangleStrip or PrimitiveTopology.TriangleFan;

    private static bool IsVisible(Node node)
    {
        for (var n = node; n is not null; n = n.Parent) if (!n.Visible) return false;
        return true;
    }
}
