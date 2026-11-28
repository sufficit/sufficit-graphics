using System.Numerics;
using System.Runtime.InteropServices;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Encodes one frame as a binary packet read by the JS executor:
/// header, globals (camera, lights, shadow), one object per draw (transforms, skin and morph info),
/// joint matrices, morph weights, the ordered draw list (opaque, then blended back to front) and the
/// shadow-caster list. Everything that needs a decision is decided here.
/// </summary>
internal sealed partial class FrameBuilder
{
    internal const int HeaderWords = 8, GlobalWords = 240, ObjectWords = 40, DrawWords = 4, ShadowDrawWords = 2, MaxLights = 8;
    private readonly Scene _scene;
    private readonly GpuResources _resources;
    private readonly List<Node> _meshNodes;
    private readonly Dictionary<Node, Matrix4x4> _world = new(ReferenceEqualityComparer.Instance);

    internal FrameBuilder(Scene scene, GpuResources resources)
    {
        (_scene, _resources) = (scene, resources);
        _meshNodes = scene.Traverse().Where(n => n.Mesh is not null).ToList();
    }

    internal byte[] Build(OrbitCamera camera, float aspect, SceneLighting lighting)
    {
        UpdateWorld();
        var view = camera.View;
        var objects = new List<float>();
        var joints = new List<Matrix4x4>();
        var weights = new List<float>();
        var opaque = new List<uint>();
        var blended = new List<(float Depth, uint[] Draw)>();
        var shadows = new List<uint>();

        foreach (var node in _meshNodes)
        {
            if (!IsVisible(node)) continue;
            var model = _world[node];
            Matrix4x4.Invert(model, out var inverse);
            var normal = Matrix4x4.Transpose(inverse);
            var jointOffset = (uint)joints.Count;
            var skinned = node.Skin is { Joints.Count: > 0 };
            if (skinned)
                for (var j = 0; j < node.Skin!.Joints.Count; j++) joints.Add(node.Skin.InverseBind(j) * _world[node.Skin.Joints[j]] * inverse);
            var nodeWeights = node.MorphWeights ?? node.Mesh!.MorphWeights;
            var depth = Vector3.Transform(model.Translation, view).Z;

            foreach (var primitive in node.Mesh!.Primitives.Where(p => p.VertexCount > 0))
            {
                var objectIndex = (uint)(objects.Count / ObjectWords);
                var morphOffset = _resources.MorphOffset(primitive);
                var targets = morphOffset >= 0 ? primitive.Targets.Count : 0;
                var weightOffset = (uint)weights.Count;
                for (var t = 0; t < targets; t++) weights.Add(t < nodeWeights.Length ? nodeWeights[t] : 0);
                AddMatrix(objects, model);
                AddMatrix(objects, normal);
                AddWords(objects, jointOffset, skinned ? 1u : 0u, (uint)Math.Max(0, morphOffset), (uint)targets);
                AddWords(objects, (uint)primitive.VertexCount, weightOffset, 0, 0);

                uint[] draw = [(uint)_resources.PipelineId(primitive.Material, primitive.Topology), (uint)_resources.MeshId(primitive),
                    (uint)_resources.MaterialId(primitive.Material), objectIndex];
                var blend = primitive.Material?.AlphaMode == AlphaMode.Blend;
                if (blend) blended.Add((depth, draw));
                else opaque.AddRange(draw);
                if (!blend && lighting.Shadows && CastsShadow(node, primitive)) { shadows.Add(draw[1]); shadows.Add(objectIndex); }
            }
        }
        // View space looks down -Z: the most negative depth is the farthest.
        foreach (var (_, draw) in blended.OrderBy(b => b.Depth)) opaque.AddRange(draw);

        var objectCount = objects.Count / ObjectWords;
        var words = new float[HeaderWords + GlobalWords + objects.Count + joints.Count * 16 + weights.Count + opaque.Count + shadows.Count];
        // Word 6 carries the globals size so the executor never hard-codes the layout.
        SetWords(words, 0, 2, (uint)(opaque.Count / DrawWords), (uint)objectCount, (uint)joints.Count, (uint)weights.Count, (uint)(shadows.Count / ShadowDrawWords), GlobalWords, 0);
        WriteGlobals(words.AsSpan(HeaderWords, GlobalWords), view * camera.Projection(aspect), camera.Position, lighting, shadows.Count > 0);
        var offset = HeaderWords + GlobalWords;
        objects.CopyTo(words, offset);
        offset += objects.Count;
        foreach (var joint in joints) { Write(words.AsSpan(offset, 16), joint); offset += 16; }
        weights.CopyTo(words, offset);
        offset += weights.Count;
        foreach (var value in opaque) words[offset++] = BitConverter.UInt32BitsToSingle(value);
        foreach (var value in shadows) words[offset++] = BitConverter.UInt32BitsToSingle(value);
        return MemoryMarshal.AsBytes(words.AsSpan()).ToArray();
    }

    // Only filled triangles cast shadows; the helper ground plane only receives them.
    private static bool CastsShadow(Node node, MeshPrimitive primitive) =>
        node.Name != "sg:ground" && primitive.Topology is PrimitiveTopology.Triangles or PrimitiveTopology.TriangleStrip or PrimitiveTopology.TriangleFan;

    private void UpdateWorld()
    {
        _world.Clear();
        foreach (var root in _scene.Nodes)
            foreach (var node in root.Traverse())
                _world[node] = node.Parent is { } parent && _world.TryGetValue(parent, out var p) ? node.LocalMatrix * p : node.LocalMatrix;
    }

    private static bool IsVisible(Node node)
    {
        for (var n = node; n is not null; n = n.Parent) if (!n.Visible) return false;
        return true;
    }
}
