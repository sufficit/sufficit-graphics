using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.WebGpu;

internal sealed partial class GpuResources
{
    // Released ids stay holes: ids are positions in the lists and the executor's arrays, so they are never reused.
    private static readonly MeshPrimitive ReleasedMesh = new();
    private static readonly TextureUpload ReleasedTexture = new(new Texture { Image = new Image { Name = "released" } }, false);
    private readonly HashSet<int> _releasedMeshes = [], _releasedMaterials = [], _releasedTextures = [];
    private readonly HashSet<int> _usedMeshes = [], _usedMaterials = [], _usedTextures = [];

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
        if (material is not null && _materialIds.TryGetValue(material, out var id)) _usedMaterials.Add(id);
    }

    /// <summary>
    /// Releases every mesh, material and texture that no node of <paramref name="meshNodes"/> references any more (water
    /// grids and the default material stay). The lists keep a placeholder at each released id so the C# copies of the
    /// geometry and images can be collected; the ids go to the pending lists for the executor to destroy. Hidden nodes
    /// and the materials of unselected variants still count as references: hide a node to keep its resources, remove
    /// it to free them. Morph deltas are not compacted. Runs on structure changes and material edits only.
    /// </summary>
    internal void Collect(IEnumerable<Node> meshNodes)
    {
        ReleasedPrimitives.Clear();
        _usedMeshes.Clear(); _usedMaterials.Clear(); _usedTextures.Clear();
        _usedMaterials.Add(_defaultMaterial);
        foreach (var id in WaterMeshes.Values) _usedMeshes.Add(id);
        foreach (var node in meshNodes)
        {
            if (node.ShadowMesh is { } proxy)
                foreach (var primitive in proxy.Primitives)
                    if (_meshIds.TryGetValue(primitive, out var shadowMesh)) _usedMeshes.Add(shadowMesh);
            foreach (var primitive in node.Mesh!.Primitives)
            {
                if (_meshIds.TryGetValue(primitive, out var mesh)) _usedMeshes.Add(mesh);
                MarkUsed(primitive.Material);
                if (primitive.VariantMappings.Count == 0) continue;
                MarkUsed(primitive.DefaultMaterial);
                foreach (var mapping in primitive.VariantMappings) MarkUsed(mapping.Material);
            }
        }
        foreach (var id in _usedMaterials)
            foreach (var texture in Materials[id].Textures)
                if (texture >= 0) _usedTextures.Add(texture);

        for (var id = 0; id < Meshes.Count; id++)
        {
            if (_usedMeshes.Contains(id) || !_releasedMeshes.Add(id)) continue;
            var primitive = Meshes[id];
            _meshIds.Remove(primitive);
            _morphOffsets.Remove(primitive);
            ReleasedPrimitives.Add(primitive);
            Meshes[id] = ReleasedMesh;
            PendingMeshReleases.Add(id);
        }
        for (var id = 0; id < Materials.Count; id++)
        {
            if (_usedMaterials.Contains(id) || !_releasedMaterials.Add(id)) continue;
            if (_materialSources[id] is { } material) _materialIds.Remove(material);
            _materialSources[id] = null;
            ChangedMaterials.Remove(id);
            PendingMaterialReleases.Add(id);
        }
        for (var id = 0; id < Textures.Count; id++)
        {
            if (_usedTextures.Contains(id) || !_releasedTextures.Add(id)) continue;
            var upload = Textures[id];
            _textureIds.Remove((upload.Texture, upload.Srgb));
            Textures[id] = ReleasedTexture;
            PendingTextureReleases.Add(id);
        }
        ForgetReleasedTexels();
    }
}
