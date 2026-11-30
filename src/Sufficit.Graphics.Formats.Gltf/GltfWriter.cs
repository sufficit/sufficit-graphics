using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Sufficit.Graphics.Animation;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.Formats.Gltf;

/// <summary>Writes a <see cref="Scene"/> as a self-contained binary glTF (GLB).</summary>
public sealed partial class GltfWriter
{
    private readonly Scene _scene;
    private readonly MemoryStream _bin = new();
    private readonly List<(int Offset, int Length, int? Stride, int? Target)> _views = [];
    private readonly List<Action<Utf8JsonWriter>> _accessors = [];
    private readonly Dictionary<object, int> _ids = new(ReferenceEqualityComparer.Instance);
    private readonly List<Node> _nodes = [];
    private readonly List<Mesh> _meshes = [];
    private readonly List<Material> _materials = [];
    private readonly List<Texture> _textures = [];
    private readonly List<Image> _images = [];
    private readonly List<Sampler> _samplers = [];
    private readonly List<Skin> _skins = [];
    private readonly List<Camera> _cameras = [];
    private readonly List<Light> _lights = [];

    private GltfWriter(Scene scene) => _scene = scene;

    /// <summary>Writes <paramref name="scene"/> to <paramref name="path"/> as GLB.</summary>
    public static void Save(Scene scene, string path)
    {
        using var stream = File.Create(path);
        WriteGlb(scene, stream);
    }

    /// <summary>Serialises <paramref name="scene"/> as GLB bytes.</summary>
    public static byte[] ToGlb(Scene scene)
    {
        using var stream = new MemoryStream();
        WriteGlb(scene, stream);
        return stream.ToArray();
    }

    /// <summary>Writes <paramref name="scene"/> as GLB into <paramref name="stream"/>.</summary>
    public static void WriteGlb(Scene scene, Stream stream)
    {
        ArgumentNullException.ThrowIfNull(scene);
        new GltfWriter(scene).Write(stream);
    }

    private static int Register<T>(Dictionary<object, int> ids, List<T> list, T item) where T : class
    {
        if (ids.TryGetValue(item, out var id)) return id;
        ids[item] = list.Count;
        list.Add(item);
        return list.Count - 1;
    }

    private void Collect()
    {
        foreach (var node in _scene.Traverse())
        {
            Register(_ids, _nodes, node);
            if (node.Mesh is { } mesh)
            {
                Register(_ids, _meshes, mesh);
                foreach (var p in mesh.Primitives)
                {
                    if (p.DefaultMaterial is { } m) CollectMaterial(m);
                    foreach (var mapping in p.VariantMappings) CollectMaterial(mapping.Material);
                }
            }
            if (node.Skin is { } skin) Register(_ids, _skins, skin);
            if (node.Camera is { } camera) Register(_ids, _cameras, camera);
            if (node.Light is { } light) Register(_ids, _lights, light);
        }
        foreach (var skin in _skins)
            foreach (var joint in skin.Joints)
                if (!_ids.ContainsKey(joint)) throw new InvalidOperationException($"Joint '{joint}' is not part of the scene graph.");
    }

    private void CollectMaterial(Material material)
    {
        Register(_ids, _materials, material);
        foreach (var reference in material.TextureReferences())
        {
            Register(_ids, _textures, reference.Texture);
            Register(_ids, _images, reference.Texture.Image);
            Register(_ids, _samplers, reference.Texture.Sampler);
        }
    }

    private int View(ReadOnlySpan<byte> data, int? target, int? stride = null)
    {
        while (_bin.Length % 4 != 0) _bin.WriteByte(0);
        var offset = (int)_bin.Length;
        _bin.Write(data);
        _views.Add((offset, data.Length, stride, target));
        return _views.Count - 1;
    }

    private int Accessor<T>(T[] values, int componentType, string type, int? target, bool minMax = false, bool normalized = false) where T : unmanaged
    {
        var view = View(MemoryMarshal.AsBytes(values.AsSpan()), target);
        var components = type switch { "SCALAR" => 1, "VEC2" => 2, "VEC3" => 3, "VEC4" => 4, "MAT4" => 16, _ => 1 };
        var count = MemoryMarshal.AsBytes(values.AsSpan()).Length / (components * (componentType switch { 5121 => 1, 5123 => 2, _ => 4 }));
        float[]? min = null, max = null;
        if (minMax && count > 0)
        {
            var floats = MemoryMarshal.Cast<T, float>(values.AsSpan());
            min = Enumerable.Repeat(float.PositiveInfinity, components).ToArray();
            max = Enumerable.Repeat(float.NegativeInfinity, components).ToArray();
            for (var i = 0; i < floats.Length; i++)
            {
                min[i % components] = Math.Min(min[i % components], floats[i]);
                max[i % components] = Math.Max(max[i % components], floats[i]);
            }
        }
        _accessors.Add(w =>
        {
            w.WriteStartObject();
            w.WriteNumber("bufferView", view);
            w.WriteNumber("componentType", componentType);
            if (normalized) w.WriteBoolean("normalized", true);
            w.WriteNumber("count", count);
            w.WriteString("type", type);
            if (min is not null) { WriteArray(w, "min", min); WriteArray(w, "max", max!); }
            w.WriteEndObject();
        });
        return _accessors.Count - 1;
    }

    private static void WriteArray(Utf8JsonWriter w, string name, ReadOnlySpan<float> values)
    {
        w.WriteStartArray(name);
        foreach (var v in values) w.WriteNumberValue(v);
        w.WriteEndArray();
    }

    private void Write(Stream stream)
    {
        Collect();
        using var json = new MemoryStream();
        using (var w = new Utf8JsonWriter(json))
        {
            w.WriteStartObject();
            w.WriteStartObject("asset");
            w.WriteString("version", "2.0");
            w.WriteString("generator", "Sufficit.Graphics");
            if (_scene.Metadata.TryGetValue("copyright", out var copyright)) w.WriteString("copyright", copyright);
            w.WriteEndObject();

            var used = new List<string>();
            if (_lights.Count > 0) used.Add(GltfExtensions.LightsPunctual);
            if (_materials.Any(m => m.Unlit)) used.Add(GltfExtensions.MaterialsUnlit);
            if (_materials.Any(m => m.EmissiveStrength != 1)) used.Add(GltfExtensions.EmissiveStrength);
            if (_materials.Any(m => Slots(m).Any(r => r?.Transform is not null))) used.Add(GltfExtensions.TextureTransform);
            used.AddRange(_materials.SelectMany(PbrExtensions).Distinct());
            if (_materials.Any(NeedsSpecularGlossiness)) used.Add(GltfExtensions.MaterialsPbrSpecularGlossiness);
            if (WritesVariants) used.Add(GltfExtensions.MaterialsVariants);
            if (_nodes.Any(n => n.Instances is not null && n.Mesh is not null)) used.Add(GltfExtensions.MeshGpuInstancing);
            if (used.Count > 0)
            {
                w.WriteStartArray("extensionsUsed");
                foreach (var e in used) w.WriteStringValue(e);
                w.WriteEndArray();
            }

            w.WriteNumber("scene", 0);
            w.WriteStartArray("scenes");
            w.WriteStartObject();
            if (_scene.Name is { } sceneName) w.WriteString("name", sceneName);
            w.WriteStartArray("nodes");
            foreach (var root in _scene.Nodes) w.WriteNumberValue(_ids[root]);
            w.WriteEndArray();
            w.WriteEndObject();
            w.WriteEndArray();

            WriteNodes(w);
            WriteMeshes(w);
            WriteMaterials(w);
            WriteTextures(w);
            WriteSkins(w);
            WriteAnimations(w);
            WriteCameras(w);
            WriteRootExtensions(w);

            if (_accessors.Count > 0)
            {
                w.WriteStartArray("accessors");
                foreach (var a in _accessors) a(w);
                w.WriteEndArray();
            }
            if (_views.Count > 0)
            {
                w.WriteStartArray("bufferViews");
                foreach (var (offset, length, stride, target) in _views)
                {
                    w.WriteStartObject();
                    w.WriteNumber("buffer", 0);
                    w.WriteNumber("byteOffset", offset);
                    w.WriteNumber("byteLength", length);
                    if (stride is { } s) w.WriteNumber("byteStride", s);
                    if (target is { } t) w.WriteNumber("target", t);
                    w.WriteEndObject();
                }
                w.WriteEndArray();
            }
            while (_bin.Length % 4 != 0) _bin.WriteByte(0);
            if (_bin.Length > 0)
            {
                w.WriteStartArray("buffers");
                w.WriteStartObject();
                w.WriteNumber("byteLength", _bin.Length);
                w.WriteEndObject();
                w.WriteEndArray();
            }
            w.WriteEndObject();
        }

        while (json.Length % 4 != 0) json.WriteByte((byte)' ');
        var total = 12 + 8 + json.Length + (_bin.Length > 0 ? 8 + _bin.Length : 0);
        Span<byte> header = stackalloc byte[12];
        BinaryPrimitives.WriteUInt32LittleEndian(header, 0x46546C67);
        BinaryPrimitives.WriteUInt32LittleEndian(header[4..], 2);
        BinaryPrimitives.WriteUInt32LittleEndian(header[8..], (uint)total);
        stream.Write(header);
        WriteChunk(stream, 0x4E4F534A, json);
        if (_bin.Length > 0) WriteChunk(stream, 0x004E4942, _bin);
    }

    private static void WriteChunk(Stream stream, uint type, MemoryStream data)
    {
        Span<byte> header = stackalloc byte[8];
        BinaryPrimitives.WriteUInt32LittleEndian(header, (uint)data.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(header[4..], type);
        stream.Write(header);
        stream.Write(data.GetBuffer(), 0, (int)data.Length);
    }

    private static IEnumerable<TextureReference?> Slots(Material m) => m.TextureReferences();

}
