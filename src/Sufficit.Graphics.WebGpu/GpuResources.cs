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
    private readonly Dictionary<(bool Blend, bool Cull, string Topology, bool Mask, ShaderFeatures Features), int> _pipelineIds = [];
    private readonly Dictionary<MeshPrimitive, int> _morphOffsets = new(ReferenceEqualityComparer.Instance), _morphRows = new(ReferenceEqualityComparer.Instance);
    private readonly List<Material?> _materialSources = [];
    private readonly int _defaultMaterial;

    /// <summary>The renderer's terrain quality (C31): which textures and shader features a terrain material gets.</summary>
    internal TerrainQuality Terrain { get; }

    internal GpuResources(Scene scene, IReadOnlyList<Effects.WaterSurface>? water = null, DebugGeometry geometry = DebugGeometry.None,
        TerrainQuality terrain = TerrainQuality.High)
    {
        (Geometry, Terrain) = (geometry, terrain);
        _defaultMaterial = AddMaterial(null);
        FindSwaying(scene.Traverse());
        foreach (var node in scene.Traverse())
        {
            if (node.Mesh is not { } mesh) continue;
            foreach (var primitive in mesh.Primitives) Include(node, primitive);
            IncludeShadowMesh(node);
        }
        foreach (var surface in water ?? [])
        {
            var segments = Math.Clamp(surface.Resolution, 2, 512);
            WaterMeshes[surface] = Meshes.Count;
            Meshes.Add(Sufficit.Graphics.Geometry.MeshBuilder.Grid(surface.Size.X, surface.Size.Y, segments));
        }
    }

    /// <summary>
    /// Registers what <paramref name="primitive"/> needs (mesh, material, textures, pipeline) unless it is already
    /// known. Scenes may gain primitives and materials after the first upload: new entries are appended to the lists
    /// and the renderer uploads whatever lies beyond its cursors.
    /// </summary>
    internal void Include(Node node, MeshPrimitive primitive)
    {
        if (primitive.VertexCount == 0) return;
        IncludeMaterial(node, primitive, primitive.Material);
        // Material variants stay resident: selecting one only changes material ids in the draws, nothing is uploaded.
        if (primitive.VariantMappings.Count > 0)
        {
            IncludeMaterial(node, primitive, primitive.DefaultMaterial);
            foreach (var mapping in primitive.VariantMappings) IncludeMaterial(node, primitive, mapping.Material);
        }
        if (_meshIds.ContainsKey(primitive)) return;
        _meshIds[primitive] = Meshes.Count;
        Meshes.Add(primitive);
        AddMorphTargets(primitive);
    }

    /// <summary>
    /// <see cref="Include"/> for a rebuild: a primitive whose mesh and material are known needs nothing here, because the
    /// part tables rebuilt next look its pipeline up when an input changed. Material variants are always checked, so
    /// that their pipelines exist before one is selected.
    /// </summary>
    internal void IncludeNew(Node node)
    {
        foreach (var primitive in node.Mesh!.Primitives)
            if (primitive.VariantMappings.Count > 0 || !_meshIds.ContainsKey(primitive)
                || primitive.Material is { } material && !_materialIds.ContainsKey(material)) Include(node, primitive);
        IncludeShadowMesh(node);
    }

    /// <summary>
    /// Registers the geometry of a node's shadow proxy (<see cref="Node.ShadowMesh"/>): meshes only, since shadow passes
    /// draw with the pipelines and materials of the parts they stand for.
    /// </summary>
    internal void IncludeShadowMesh(Node node)
    {
        if (node.ShadowMesh is not { } proxy) return;
        foreach (var primitive in proxy.Primitives)
        {
            if (primitive.VertexCount == 0 || _meshIds.ContainsKey(primitive)) continue;
            _meshIds[primitive] = Meshes.Count;
            Meshes.Add(primitive);
        }
    }

    /// <summary>
    /// The mesh that casts the shadow of primitive <paramref name="index"/> of <paramref name="node"/>'s mesh: its own, the
    /// proxy's primitive of the same index, or -1 when the proxy has none (the primitive then casts nothing). Morphed and
    /// alpha-masked primitives keep their own geometry, unless the proxy is empty: then the whole node casts nothing.
    /// </summary>
    internal int ShadowMeshId(Node node, MeshPrimitive primitive, int index)
    {
        if (node.ShadowMesh is { Primitives.Count: 0 }) return -1;
        if (node.ShadowMesh is not { } proxy || primitive.Targets.Count > 0 || primitive.Material?.AlphaMode == AlphaMode.Mask) return MeshId(primitive);
        return index < proxy.Primitives.Count && _meshIds.TryGetValue(proxy.Primitives[index], out var id) ? id : -1;
    }

    private void IncludeMaterial(Node node, MeshPrimitive primitive, Material? material)
    {
        PipelineId(node, primitive, material);
        if (material is not null && !_materialIds.ContainsKey(material)) _materialIds[material] = AddMaterial(material);
    }

    /// <summary>How meshes and pipelines are built (<see cref="DebugView.Wireframe"/> and <see cref="DebugView.Overdraw"/> need their own).</summary>
    internal DebugGeometry Geometry { get; }

    /// <summary>
    /// The vertex streams of mesh <paramref name="id"/> as uploaded: without shared vertices for the wireframe view (water
    /// grids excepted: their own shader draws them).
    /// </summary>
    internal (byte[] Positions, byte[] Normals, byte[] Uvs, byte[] Colors, byte[] Joints, byte[] Weights, byte[] Tangents, byte[] Indices, int IndexCount)
        Streams(int id) => VertexStreams.Build(Meshes[id], Geometry == DebugGeometry.Wireframe && !WaterMeshes.ContainsValue(id));

    /// <summary>Grid mesh id of each water surface.</summary>
    internal Dictionary<Effects.WaterSurface, int> WaterMeshes { get; } = new(ReferenceEqualityComparer.Instance);

    internal List<TextureUpload> Textures { get; } = [];
    internal List<MaterialUpload> Materials { get; } = [];

    /// <summary>Name of the material with GPU id <paramref name="id"/> (debug labels only: a linear search).</summary>
    internal string? MaterialName(int id)
    {
        foreach (var (material, materialId) in _materialIds) if (materialId == id) return material.Name;
        return null;
    }
    internal List<MeshPrimitive> Meshes { get; } = [];
    internal List<PipelineKey> Pipelines { get; } = [];

    /// <summary>Morph deltas as vec4 rows: for each target, positions then normals (vertexCount rows each).</summary>
    internal List<float> MorphDeltas { get; } = [];

    internal int MeshId(MeshPrimitive primitive) => _meshIds[primitive];

    /// <summary>First vec4 row of the primitive's morph deltas, or -1 without targets.</summary>
    internal int MorphOffset(MeshPrimitive primitive) => _morphOffsets.TryGetValue(primitive, out var offset) ? offset : -1;

    /// <summary>Rows per target and attribute in the morph deltas: the vertex count, or the corner count for the wireframe view.</summary>
    internal int MorphVertices(MeshPrimitive primitive) => _morphRows.TryGetValue(primitive, out var rows) ? rows : primitive.VertexCount;

    internal int MaterialId(Material? material) => material is not null && _materialIds.TryGetValue(material, out var id) ? id : _defaultMaterial;

    internal int PipelineId(Node node, MeshPrimitive primitive, Material? material)
    {
        var features = ShaderFeatureSet.Of(material, Terrain);
        if (IsStill(node, primitive, material)) features |= ShaderFeatures.StillVertices;
        // Transmissive materials draw after the opaque scene is copied, like blended ones (no depth writes).
        var key = (material?.AlphaMode == AlphaMode.Blend || material?.TransmissionFactor > 0, !(material?.DoubleSided ?? false),
            VertexStreams.Topology(primitive.Topology), material?.AlphaMode == AlphaMode.Mask, features);
        if (_pipelineIds.TryGetValue(key, out var id)) return id;
        _pipelineIds[key] = Pipelines.Count;
        Pipelines.Add(new PipelineKey(key.Item1, key.Item2, key.Item3, key.Item4, key.Item5));
        return Pipelines.Count - 1;
    }

    private void AddMorphTargets(MeshPrimitive primitive)
    {
        if (primitive.Targets.Count == 0) return;
        _morphOffsets[primitive] = MorphDeltas.Count / 4;
        // The wireframe view uploads one vertex per triangle corner: the deltas follow the corners.
        var corners = Geometry == DebugGeometry.Wireframe && VertexStreams.Expands(primitive) ? VertexStreams.TriangleIndices(primitive) : null;
        var rows = _morphRows[primitive] = corners?.Length ?? primitive.VertexCount;
        foreach (var target in primitive.Targets)
            foreach (var deltas in new[] { target.Positions, target.Normals })
                for (var row = 0; row < rows; row++)
                {
                    var v = corners is null ? row : (int)corners[row];
                    var d = deltas is not null && v < deltas.Length ? deltas[v] : System.Numerics.Vector3.Zero;
                    MorphDeltas.Add(d.X); MorphDeltas.Add(d.Y); MorphDeltas.Add(d.Z); MorphDeltas.Add(0);
                }
    }

    private int AddMaterial(Material? material)
    {
        var textures = new int[TextureBindings];
        FillTextureIds(material, textures);
        Materials.Add(new MaterialUpload(MaterialBlock.Build(material, Terrain), textures));
        _materialSources.Add(material);
        _materialMoves.Add(Moves(material));
        return Materials.Count - 1;
    }

    /// <summary>Texture bindings per material: the core slots, then the extension units.</summary>
    internal const int TextureBindings = MaterialBlock.CoreSlots + MaterialBlock.UnitCount;

    // Texture ids per binding (-1 for none): core slots in order (base colour and emissive are sRGB), then the units.
    private void FillTextureIds(Material? material, Span<int> ids)
    {
        ids.Fill(-1);
        if (material is null) return;
        for (var slot = 0; slot < MaterialBlock.CoreSlots; slot++)
            if (MaterialBlock.Slot(material, slot, Terrain) is { } reference && !reference.Texture.Image.Data.IsEmpty)
                ids[slot] = TextureId(reference.Texture, MaterialBlock.CoreSrgb(material, slot));
        var scratch = MaterialBlock.Scratch.Get();
        var (unitSlot, unitNeed) = (scratch.UnitSlot, scratch.UnitNeed);
        var units = MaterialBlock.AssignUnits(material, scratch.SlotUnit, unitSlot, unitNeed, Terrain);
        for (var u = 0; u < units; u++)
            ids[MaterialBlock.CoreSlots + u] = TextureId(MaterialBlock.Slot(material, unitSlot[u], Terrain)!.Texture, unitNeed[u] == 1);
    }

    private int TextureId(Texture texture, bool srgb)
    {
        if (_textureIds.TryGetValue((texture, srgb), out var id)) return id;
        _textureIds[(texture, srgb)] = Textures.Count;
        TrackRaw(Textures.Count, texture);
        Textures.Add(new TextureUpload(texture, srgb));
        return Textures.Count - 1;
    }
}
