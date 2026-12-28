using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.WebGpu;

internal sealed partial class GpuResources
{
    // Released ids stay holes: ids are positions in the lists and the executor's arrays, so they are never reused.
    private static readonly MeshPrimitive ReleasedMesh = new();
    private static readonly TextureUpload ReleasedTexture = new(new Texture { Image = new Image { Name = "released" } }, false);
    private readonly HashSet<int> _releasedMeshes = [], _releasedMaterials = [], _releasedTextures = [];
    // Per id: the last collection that found it referenced.
    private int[] _usedMeshes = [], _usedMaterials = [], _usedTextures = [];
    private int _collection;

    /// <summary>Released ids not yet sent to the executor.</summary>
    internal List<int> PendingMeshReleases { get; } = [];
    internal List<int> PendingMaterialReleases { get; } = [];
    internal List<int> PendingTextureReleases { get; } = [];

    /// <summary>Primitives released by the last <see cref="Collect"/>, so caches keyed by primitive can drop them.</summary>
    internal List<MeshPrimitive> ReleasedPrimitives { get; } = [];

    internal bool IsMeshReleased(int id) => _releasedMeshes.Contains(id);
    internal bool IsMaterialReleased(int id) => _releasedMaterials.Contains(id);
    internal bool IsTextureReleased(int id) => _releasedTextures.Contains(id);

    private void MarkUsed(Material? material)
    {
        if (material is not null && _materialIds.TryGetValue(material, out var id)) _usedMaterials[id] = _collection;
    }

    /// <summary>
    /// Releases every mesh, material and texture that no node of <paramref name="meshNodes"/> references any more (water
    /// grids and the default material stay). The lists keep a placeholder at each released id so the C# copies of the
    /// geometry and images can be collected; the ids go to the pending lists for the executor to destroy. Hidden nodes
    /// and the materials of unselected variants still count as references: hide a node to keep its resources, remove
    /// it to free them. Morph deltas are not compacted. Runs on structure changes and material edits only, and visits
    /// the live resources alone: the holes left by released ids cost nothing.
    /// </summary>
    internal void Collect(IEnumerable<Node> meshNodes)
    {
        ReleasedPrimitives.Clear();
        _collection++;
        Fit(ref _usedMeshes, Meshes.Count);
        Fit(ref _usedMaterials, Materials.Count);
        Fit(ref _usedTextures, Textures.Count);
        foreach (var node in meshNodes)
        {
            if (node.ShadowMesh is { } proxy)
                foreach (var primitive in proxy.Primitives)
                    if (_meshIds.TryGetValue(primitive, out var shadowMesh)) _usedMeshes[shadowMesh] = _collection;
            foreach (var primitive in node.Mesh!.Primitives)
            {
                if (_meshIds.TryGetValue(primitive, out var mesh)) _usedMeshes[mesh] = _collection;
                MarkUsed(primitive.Material);
                if (primitive.VariantMappings.Count == 0) continue;
                MarkUsed(primitive.DefaultMaterial);
                foreach (var mapping in primitive.VariantMappings) MarkUsed(mapping.Material);
            }
        }
        // Water grids and the default material are not in these dictionaries, so they are never released. Removing the
        // current entry does not disturb the enumeration.
        foreach (var (primitive, id) in _meshIds)
        {
            if (_usedMeshes[id] == _collection || !_releasedMeshes.Add(id)) continue;
            _meshIds.Remove(primitive);
            _morphOffsets.Remove(primitive);
            ReleasedPrimitives.Add(primitive);
            Meshes[id] = ReleasedMesh;
            PendingMeshReleases.Add(id);
        }
        MarkTextures(_defaultMaterial);
        foreach (var (material, id) in _materialIds)
        {
            if (_usedMaterials[id] == _collection)
            {
                MarkTextures(id);
                continue;
            }
            if (!_releasedMaterials.Add(id)) continue;
            _materialIds.Remove(material);
            _materialSources[id] = null;
            ChangedMaterials.Remove(id);
            PendingMaterialReleases.Add(id);
        }
        foreach (var (key, id) in _textureIds)
        {
            if (_usedTextures[id] == _collection || !_releasedTextures.Add(id)) continue;
            _textureIds.Remove(key);
            Textures[id] = ReleasedTexture;
            PendingTextureReleases.Add(id);
        }
        ForgetReleasedTexels();
    }

    private void MarkTextures(int material)
    {
        foreach (var texture in Materials[material].Textures)
            if (texture >= 0) _usedTextures[texture] = _collection;
    }

    private static void Fit(ref int[] used, int count)
    {
        if (used.Length < count) Array.Resize(ref used, Math.Max(count, used.Length * 2));
    }
}
