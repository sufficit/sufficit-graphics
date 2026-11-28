using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Assigns GPU ids to the resources of a scene and records what must be uploaded. Pure C#: the renderer
/// replays <see cref="Textures"/>, <see cref="Materials"/>, <see cref="Meshes"/> and <see cref="Pipelines"/> through JS.
/// </summary>
internal sealed partial class GpuResources
{
    private readonly Dictionary<(Texture, bool), int> _textureIds = [];
    private readonly Dictionary<Material, int> _materialIds = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<MeshPrimitive, int> _meshIds = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<(bool Blend, bool Cull, string Topology), int> _pipelineIds = [];
    private readonly int _defaultMaterial;

    internal GpuResources(Scene scene)
    {
        _defaultMaterial = AddMaterial(null);
        foreach (var node in scene.Traverse())
        {
            if (node.Mesh is not { } mesh) continue;
            foreach (var primitive in mesh.Primitives.Where(p => p.VertexCount > 0))
            {
                if (_meshIds.ContainsKey(primitive)) continue;
                PipelineId(primitive.Material, primitive.Topology);
                _meshIds[primitive] = Meshes.Count;
                Meshes.Add(primitive);
                if (primitive.Material is { } material && !_materialIds.ContainsKey(material)) _materialIds[material] = AddMaterial(material);
            }
        }
    }

    internal List<TextureUpload> Textures { get; } = [];
    internal List<MaterialUpload> Materials { get; } = [];
    internal List<MeshPrimitive> Meshes { get; } = [];
    internal List<PipelineKey> Pipelines { get; } = [];

    internal int MeshId(MeshPrimitive primitive) => _meshIds[primitive];

    internal int MaterialId(Material? material) => material is not null && _materialIds.TryGetValue(material, out var id) ? id : _defaultMaterial;

    internal int PipelineId(Material? material, PrimitiveTopology topology)
    {
        var key = (material?.AlphaMode == AlphaMode.Blend, !(material?.DoubleSided ?? false), VertexStreams.Topology(topology));
        if (_pipelineIds.TryGetValue(key, out var id)) return id;
        _pipelineIds[key] = Pipelines.Count;
        Pipelines.Add(new PipelineKey(key.Item1, key.Item2, key.Item3));
        return Pipelines.Count - 1;
    }

    private int AddMaterial(Material? material)
    {
        var slots = MaterialBlock.Slots(material);
        var textures = new int[slots.Length];
        for (var i = 0; i < slots.Length; i++)
        {
            // Base colour and emissive are sRGB; data maps are linear.
            textures[i] = slots[i] is { } reference && !reference.Texture.Image.Data.IsEmpty ? TextureId(reference.Texture, i is 0 or 4) : -1;
        }
        Materials.Add(new MaterialUpload(MaterialBlock.Build(material), textures));
        return Materials.Count - 1;
    }

    private int TextureId(Texture texture, bool srgb)
    {
        if (_textureIds.TryGetValue((texture, srgb), out var id)) return id;
        _textureIds[(texture, srgb)] = Textures.Count;
        Textures.Add(new TextureUpload(texture, srgb));
        return Textures.Count - 1;
    }
}
