using System.Runtime.InteropServices;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.WebGpu;

internal sealed partial class GpuResources
{
    /// <summary>Ids of materials whose uniform or textures changed since the renderer last took them.</summary>
    internal List<int> ChangedMaterials { get; } = [];

    /// <summary>A material in <see cref="ChangedMaterials"/> binds other textures: its uniform alone is not enough.</summary>
    internal bool MaterialBindingsChanged { get; set; }

    private readonly float[] _refreshBlock = new float[MaterialBlock.Floats];
    private readonly int[] _refreshTextures = new int[TextureBindings];

    /// <summary>Times <see cref="RefreshMaterials"/> found an edit that can change the draw items.</summary>
    internal int MaterialEdits { get; private set; }

    /// <summary>
    /// Compares every registered material with what was uploaded and records the ones edited since (colour, factors,
    /// textures, alpha mode). Returns true when an edit can change the draw items or a shadow map; an edit of the shading
    /// factors or texture offsets alone (see <see cref="OnlyShadingFactors"/>) is only uploaded. No allocation while nothing changes.
    /// </summary>
    internal bool RefreshMaterials()
    {
        // Reused buffers instead of stackalloc: the browser runtime corrupted the block written under nested stackallocs,
        // so every frame re-uploaded materials with broken texture transforms (TextureTransformMultiTest).
        Span<float> block = _refreshBlock;
        Span<int> textures = _refreshTextures;
        var rebuild = false;
        for (var id = 0; id < _materialSources.Count; id++)
        {
            if (_materialSources[id] is not { } material) continue;
            // Wind, press and ground cover are not in the uniform, but they decide the vertex shader of the parts.
            if (Moves(material) != _materialMoves[id]) (_materialMoves[id], rebuild) = (!_materialMoves[id], true);
            block.Clear();
            MaterialBlock.Write(material, block, Terrain);
            var upload = Materials[id];
            var same = MemoryMarshal.AsBytes(block).SequenceEqual(upload.Uniform);
            FillTextureIds(material, textures);
            var sameTextures = textures.SequenceEqual(upload.Textures);
            if (same && sameTextures) continue;
            MaterialBindingsChanged |= !sameTextures;
            rebuild |= !sameTextures || !OnlyShadingFactors(material, block, MemoryMarshal.Cast<byte, float>(upload.Uniform));
            Materials[id] = new MaterialUpload(MemoryMarshal.AsBytes(block).ToArray(), textures.ToArray());
            if (!ChangedMaterials.Contains(id)) ChangedMaterials.Add(id);
        }
        if (rebuild) MaterialEdits++;
        return rebuild;
    }

    // Leading words of the block that only the surface shading reads: base colour, emissive, metallic and roughness.
    private const int ShadingFactorWords = 10;

    /// <summary>
    /// The edit left everything but the shading factors and the texture offsets alone, so pipeline, textures and draw order
    /// stay: a texture can scroll every frame. Shadow maps stay too, except for a cut-out (its alpha decides the holes) and
    /// a transmissive material (its colour tints the light).
    /// </summary>
    private static bool OnlyShadingFactors(Material material, ReadOnlySpan<float> block, ReadOnlySpan<float> uploaded)
    {
        if (material.AlphaMode == AlphaMode.Mask || material.TransmissionFactor > 0) return false;
        for (var word = ShadingFactorWords; word < block.Length; word++)
            if (BitConverter.SingleToInt32Bits(block[word]) != BitConverter.SingleToInt32Bits(uploaded[word]) && !IsTextureOffset(word))
                return false;
        return true;
    }

    // The third word of both rows of a slot entry (MaterialBlock.WriteSlot).
    private static bool IsTextureOffset(int word) =>
        word is >= MaterialBlock.SlotTable and < MaterialBlock.TerrainTable && (word - MaterialBlock.SlotTable) % 4 == 2;
}
