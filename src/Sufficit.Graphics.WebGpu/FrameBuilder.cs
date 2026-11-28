using System.Numerics;
using System.Runtime.InteropServices;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Encodes one frame as a binary packet: header, globals, per-object transforms, skin joint matrices and the
/// ordered draw list (opaque first, then blended back to front). The JS layer only uploads and replays it.
/// </summary>
internal sealed class FrameBuilder
{
    internal const int HeaderWords = 4, GlobalWords = 40, ObjectWords = 36, DrawWords = 4;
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
        var viewProj = view * camera.Projection(aspect);
        var objects = new List<float>(_meshNodes.Count * ObjectWords);
        var joints = new List<Matrix4x4>();
        var opaque = new List<uint>();
        var blended = new List<(float Depth, uint[] Draw)>();

        var objectIndex = 0u;
        foreach (var node in _meshNodes)
        {
            if (!IsVisible(node)) continue;
            var model = _world[node];
            var skinned = node.Skin is { Joints.Count: > 0 };
            var jointOffset = (uint)joints.Count;
            if (skinned)
            {
                var skin = node.Skin!;
                Matrix4x4.Invert(model, out var inverseMesh);
                for (var j = 0; j < skin.Joints.Count; j++) joints.Add(skin.InverseBind(j) * _world[skin.Joints[j]] * inverseMesh);
            }
            Matrix4x4.Invert(model, out var inverse);
            AddMatrix(objects, model);
            AddMatrix(objects, Matrix4x4.Transpose(inverse));
            objects.Add(BitConverter.UInt32BitsToSingle(jointOffset));
            objects.Add(BitConverter.UInt32BitsToSingle(skinned ? 1u : 0u));
            objects.Add(0);
            objects.Add(0);

            var depth = Vector3.Transform(model.Translation, view).Z;
            foreach (var primitive in node.Mesh!.Primitives.Where(p => p.VertexCount > 0))
            {
                uint[] draw = [(uint)_resources.PipelineId(primitive.Material, primitive.Topology), (uint)_resources.MeshId(primitive),
                    (uint)_resources.MaterialId(primitive.Material), objectIndex];
                if (primitive.Material?.AlphaMode == AlphaMode.Blend) blended.Add((depth, draw));
                else opaque.AddRange(draw);
            }
            objectIndex++;
        }
        // View space looks down -Z: the most negative depth is the farthest.
        foreach (var (_, draw) in blended.OrderBy(b => b.Depth)) opaque.AddRange(draw);

        var words = new float[HeaderWords + GlobalWords + objects.Count + joints.Count * 16 + opaque.Count];
        words[0] = BitConverter.UInt32BitsToSingle(1);
        words[1] = BitConverter.UInt32BitsToSingle((uint)(opaque.Count / DrawWords));
        words[2] = BitConverter.UInt32BitsToSingle(objectIndex);
        words[3] = BitConverter.UInt32BitsToSingle((uint)joints.Count);
        WriteGlobals(words.AsSpan(HeaderWords, GlobalWords), viewProj, camera.Position, lighting);
        var offset = HeaderWords + GlobalWords;
        objects.CopyTo(words, offset);
        offset += objects.Count;
        foreach (var joint in joints) { Write(words.AsSpan(offset, 16), joint); offset += 16; }
        foreach (var value in opaque) words[offset++] = BitConverter.UInt32BitsToSingle(value);
        return MemoryMarshal.AsBytes(words.AsSpan()).ToArray();
    }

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

    private void WriteGlobals(Span<float> g, Matrix4x4 viewProj, Vector3 cameraPosition, SceneLighting lighting)
    {
        Write(g[..16], viewProj);
        Set(g, 16, new Vector4(cameraPosition, 1));
        var (direction, color) = (lighting.SunDirection, lighting.SunColor * lighting.SunIntensity);
        if (_scene.Traverse().FirstOrDefault(n => n.Light is { Kind: LightKind.Directional }) is { } sun)
        {
            direction = Vector3.TransformNormal(-Vector3.UnitZ, _world[sun]);
            color = sun.Light!.Color * sun.Light.Intensity;
        }
        Set(g, 20, new Vector4(Vector3.Normalize(direction), 0));
        Set(g, 24, new Vector4(color, 0));
        Set(g, 28, new Vector4(lighting.SkyColor * lighting.HemisphereIntensity, 0));
        Set(g, 32, new Vector4(lighting.GroundColor * lighting.HemisphereIntensity, 0));
        Set(g, 36, new Vector4(lighting.Exposure, 1 / lighting.Gamma, 0, 0));
    }

    private static void AddMatrix(List<float> list, Matrix4x4 m)
    {
        Span<float> tmp = stackalloc float[16];
        Write(tmp, m);
        foreach (var f in tmp) list.Add(f);
    }

    // Row-vector Matrix4x4 memory uploaded as-is reads as its transpose in WGSL, so `M * v` equals `v * M`.
    private static void Write(Span<float> d, Matrix4x4 m) => MemoryMarshal.Cast<Matrix4x4, float>(MemoryMarshal.CreateReadOnlySpan(ref m, 1)).CopyTo(d);

    private static void Set(Span<float> d, int offset, Vector4 v) => (d[offset], d[offset + 1], d[offset + 2], d[offset + 3]) = (v.X, v.Y, v.Z, v.W);
}
