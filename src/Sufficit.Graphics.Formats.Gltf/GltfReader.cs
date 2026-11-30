using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using System.Text.Json;
using Sufficit.Graphics.Animation;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.Formats.Gltf;

/// <summary>Reads glTF 2.0 (<c>.gltf</c> with external or embedded buffers) and binary GLB into a <see cref="Scene"/>.</summary>
public sealed partial class GltfReader
{
    private const uint GlbMagic = 0x46546C67, JsonChunk = 0x4E4F534A, BinChunk = 0x004E4942;

    private readonly JsonElement _root;
    private readonly GltfReadOptions _options;
    private readonly byte[]? _glbBinary;
    private readonly byte[]?[] _buffers;
    private readonly Scene _scene = new();
    private readonly Node[] _nodes;
    private readonly Mesh[] _meshes;
    private readonly Material[] _materials;
    private readonly Texture?[] _textures;
    private readonly Image[] _images;
    private readonly Sampler[] _samplers;
    private readonly Camera[] _cameras;
    private readonly Light[] _lights;
    private readonly Skin[] _skins;

    private GltfReader(JsonElement root, byte[]? glbBinary, GltfReadOptions options)
    {
        _root = root;
        _glbBinary = glbBinary;
        _options = options;
        _buffers = new byte[]?[Count("buffers")];
        _nodes = new Node[Count("nodes")];
        _meshes = new Mesh[Count("meshes")];
        _materials = new Material[Count("materials")];
        _textures = new Texture?[Count("textures")];
        _images = new Image[Count("images")];
        _samplers = new Sampler[Count("samplers")];
        _cameras = new Camera[Count("cameras")];
        _skins = new Skin[Count("skins")];
        _lights = Root(GltfExtensions.LightsPunctual) is { } lights && lights.TryGetProperty("lights", out var list)
            ? new Light[list.GetArrayLength()] : [];
    }

    /// <summary>Loads a <c>.gltf</c> or <c>.glb</c> file; external resources resolve next to it.</summary>
    public static Scene Load(string path, GltfReadOptions? options = null)
    {
        options ??= new GltfReadOptions();
        var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        options.ResolveUri ??= uri => ResolveFile(directory, uri);
        using var stream = File.OpenRead(path);
        var scene = Read(stream, options);
        scene.Name ??= Path.GetFileNameWithoutExtension(path);
        return scene;
    }

    /// <summary>Reads a glTF JSON or GLB stream.</summary>
    public static Scene Read(Stream stream, GltfReadOptions? options = null)
    {
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return Read(memory.GetBuffer().AsSpan(0, (int)memory.Length), options);
    }

    /// <summary>Reads glTF JSON or GLB bytes.</summary>
    public static Scene Read(ReadOnlySpan<byte> data, GltfReadOptions? options = null)
    {
        options ??= new GltfReadOptions();
        byte[]? binary = null;
        ReadOnlySpan<byte> json = data;
        if (data.Length >= 12 && BinaryPrimitives.ReadUInt32LittleEndian(data) == GlbMagic)
        {
            var version = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
            if (version != 2) throw new GltfException($"GLB version {version} is not supported.");
            var length = (int)Math.Min(data.Length, BinaryPrimitives.ReadUInt32LittleEndian(data[8..]));
            json = default;
            for (var offset = 12; offset + 8 <= length;)
            {
                var chunkLength = (int)BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
                var chunkType = BinaryPrimitives.ReadUInt32LittleEndian(data[(offset + 4)..]);
                if (offset + 8 + chunkLength > length) throw new GltfException("GLB chunk exceeds the file length.");
                var chunk = data.Slice(offset + 8, chunkLength);
                if (chunkType == JsonChunk && json.IsEmpty) json = chunk;
                else if (chunkType == BinChunk && binary is null) binary = chunk.ToArray();
                offset += 8 + ((chunkLength + 3) & ~3);
            }
            if (json.IsEmpty) throw new GltfException("GLB has no JSON chunk.");
        }
        if (json.Length >= 3 && json[0] == 0xEF && json[1] == 0xBB && json[2] == 0xBF) json = json[3..];

        using var activity = GltfTelemetry.Source.StartActivity("graphics.gltf.read");
        using var document = JsonDocument.Parse(json.ToArray(), new JsonDocumentOptions { AllowTrailingCommas = true });
        var reader = new GltfReader(document.RootElement, binary, options);
        return reader.Build();
    }

    private Scene Build()
    {
        var asset = Required(_root, "asset");
        var version = asset.TryGetProperty("version", out var v) ? v.GetString() : null;
        if (version is null || !version.StartsWith("2.", StringComparison.Ordinal))
            throw new GltfException($"glTF version '{version}' is not supported; expected 2.x.");
        foreach (var key in new[] { "generator", "copyright", "version" })
            if (asset.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String)
                _scene.Metadata[key] = value.GetString()!;

        if (_root.TryGetProperty("extensionsRequired", out var required))
        {
            var missing = required.EnumerateArray().Select(e => e.GetString()!)
                .Where(e => !GltfExtensions.Supported.Contains(e) && !(e == GltfExtensions.DracoMeshCompression && _options.DracoDecoder is not null)).ToArray();
            if (missing.Contains(GltfExtensions.DracoMeshCompression)) throw new GltfException(DracoMissingMessage);
            if (missing.Length > 0) throw new GltfException($"Required glTF extensions are not supported: {string.Join(", ", missing)}.");
        }

        for (var i = 0; i < _samplers.Length; i++) _samplers[i] = ReadSampler(Item("samplers", i));
        for (var i = 0; i < _images.Length; i++) _images[i] = ReadImage(Item("images", i), i);
        for (var i = 0; i < _textures.Length; i++) _textures[i] = ReadTexture(Item("textures", i));
        for (var i = 0; i < _materials.Length; i++) _materials[i] = ReadMaterial(Item("materials", i));
        ReadVariants();
        for (var i = 0; i < _meshes.Length; i++) _meshes[i] = ReadMesh(Item("meshes", i));
        for (var i = 0; i < _cameras.Length; i++) _cameras[i] = ReadCamera(Item("cameras", i));
        if (_lights.Length > 0)
        {
            var list = Root(GltfExtensions.LightsPunctual)!.Value.GetProperty("lights");
            for (var i = 0; i < _lights.Length; i++) _lights[i] = ReadLight(list[i]);
        }
        for (var i = 0; i < _nodes.Length; i++) _nodes[i] = new Node();
        for (var i = 0; i < _skins.Length; i++) _skins[i] = new Skin();
        for (var i = 0; i < _nodes.Length; i++) ReadNode(Item("nodes", i), _nodes[i]);
        for (var i = 0; i < _skins.Length; i++) ReadSkin(Item("skins", i), _skins[i]);
        if (_root.TryGetProperty("animations", out var animations))
            foreach (var animation in animations.EnumerateArray()) _scene.Animations.Add(ReadAnimation(animation));

        _scene.Images.AddRange(_images);
        _scene.Textures.AddRange(_textures.Where(t => t is not null)!);
        _scene.Materials.AddRange(_materials);
        _scene.Meshes.AddRange(_meshes);
        _scene.Cameras.AddRange(_cameras);
        _scene.Lights.AddRange(_lights);
        _scene.Skins.AddRange(_skins);

        var sceneIndex = _options.SceneIndex ?? (_root.TryGetProperty("scene", out var s) ? s.GetInt32() : 0);
        if (Count("scenes") > 0)
        {
            var scene = Item("scenes", sceneIndex);
            _scene.Name = Name(scene);
            if (scene.TryGetProperty("nodes", out var roots))
                foreach (var root in roots.EnumerateArray()) _scene.Nodes.Add(NodeAt(root.GetInt32()));
        }
        else
        {
            // Libraries may omit scenes; expose every parentless node.
            _scene.Nodes.AddRange(_nodes.Where(n => n.Parent is null));
        }
        CollectNotes();
        return _scene;
    }

    private static byte[]? ResolveFile(string directory, string uri)
    {
        var relative = Uri.UnescapeDataString(uri).Replace('\\', Path.DirectorySeparatorChar);
        var path = Path.GetFullPath(Path.Combine(directory, relative));
        return File.Exists(path) ? File.ReadAllBytes(path) : null;
    }

    private int Count(string name) => _root.TryGetProperty(name, out var array) && array.ValueKind == JsonValueKind.Array ? array.GetArrayLength() : 0;

    private JsonElement Item(string name, int index)
    {
        if (!_root.TryGetProperty(name, out var array) || index < 0 || index >= array.GetArrayLength())
            throw new GltfException($"Reference {name}[{index}] does not exist.");
        return array[index];
    }

    private JsonElement? Root(string extension) =>
        _root.TryGetProperty("extensions", out var extensions) && extensions.TryGetProperty(extension, out var value) ? value : null;

    private static JsonElement Required(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) ? value : throw new GltfException($"Missing required property '{name}'.");

    private static string? Name(JsonElement element) => element.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : null;

    private static float Float(JsonElement element, string name, float fallback) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetSingle() : fallback;

    private static int Int(JsonElement element, string name, int fallback) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetInt32() : fallback;

    private static float[] Floats(JsonElement element, string name, float[] fallback) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray().Select(e => e.GetSingle()).ToArray() : fallback;

    private static JsonElement? Extension(JsonElement element, string name) =>
        element.TryGetProperty("extensions", out var extensions) && extensions.TryGetProperty(name, out var value) ? value : null;

    private Node NodeAt(int index) => index >= 0 && index < _nodes.Length ? _nodes[index] : throw new GltfException($"Reference nodes[{index}] does not exist.");

    private byte[] Buffer(int index)
    {
        if (index < 0 || index >= _buffers.Length) throw new GltfException($"Reference buffers[{index}] does not exist.");
        if (_buffers[index] is { } cached) return cached;
        var buffer = Item("buffers", index);
        byte[] data;
        if (buffer.TryGetProperty("uri", out var uri))
            data = LoadUri(uri.GetString()!) ?? throw new GltfException($"Buffer '{uri.GetString()}' could not be resolved.");
        else data = _glbBinary ?? throw new GltfException($"Buffer {index} has no URI and the asset has no GLB binary chunk.");
        var declared = Int(buffer, "byteLength", data.Length);
        if (data.Length < declared) throw new GltfException($"Buffer {index} is {data.Length} bytes; {declared} declared.");
        return _buffers[index] = data;
    }

    private byte[]? LoadUri(string uri)
    {
        if (uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            var comma = uri.IndexOf(',');
            if (comma < 0) throw new GltfException("Malformed data URI.");
            var header = uri.AsSpan(5, comma - 5);
            var payload = uri[(comma + 1)..];
            return header.EndsWith(";base64", StringComparison.OrdinalIgnoreCase)
                ? Convert.FromBase64String(payload)
                : Encoding.UTF8.GetBytes(Uri.UnescapeDataString(payload));
        }
        return _options.ResolveUri?.Invoke(uri);
    }

    private ReadOnlyMemory<byte> BufferView(int index, out int stride)
    {
        var view = Item("bufferViews", index);
        stride = Int(view, "byteStride", 0);
        if (Extension(view, GltfExtensions.MeshoptCompression) is { } meshopt) return DecodeMeshopt(index, view, meshopt);
        var buffer = Buffer(Required(view, "buffer").GetInt32());
        var offset = Int(view, "byteOffset", 0);
        var length = Required(view, "byteLength").GetInt32();
        if (offset < 0 || length < 0 || offset + length > buffer.Length) throw new GltfException($"bufferViews[{index}] exceeds its buffer.");
        return buffer.AsMemory(offset, length);
    }
}
