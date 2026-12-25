using System.Runtime.InteropServices;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.WebGpu;

internal sealed partial class GpuResources
{
    /// <summary>Ids of materials whose uniform or textures changed since the renderer last took them.</summary>
    internal List<int> ChangedMaterials { get; } = [];

    private readonly float[] _refreshBlock = new float[MaterialBlock.Floats];
    private readonly int[] _refreshTextures = new int[TextureBindings];

    /// <summary>
    /// Compares every registered material with what was uploaded and records the ones edited since (colour, factors,
    /// textures, alpha mode). Returns true when an edit can change the draw items or a shadow map; an edit of the shading
    /// factors alone (see <see cref="OnlyShadingFactors"/>) is only uploaded. No allocation while nothing changes.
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
            rebuild |= !sameTextures || !OnlyShadingFactors(material, MemoryMarshal.AsBytes(block), upload.Uniform);
            Materials[id] = new MaterialUpload(MemoryMarshal.AsBytes(block).ToArray(), textures.ToArray());
            if (!ChangedMaterials.Contains(id)) ChangedMaterials.Add(id);
        }
        return rebuild;
    }

    // Leading words of the block that only the surface shading reads: base colour, emissive, metallic and roughness.
    private const int ShadingFactorWords = 10;

    /// <summary>
    /// The edit left everything after the shading factors alone, so pipeline, textures and draw order stay. Shadow maps
    /// stay too, except for a cut-out (its alpha decides the holes) and a transmissive material (its colour tints the light).
    /// </summary>
    private static bool OnlyShadingFactors(Material material, ReadOnlySpan<byte> block, ReadOnlySpan<byte> uploaded) =>
        material.AlphaMode != AlphaMode.Mask && !(material.TransmissionFactor > 0)
        && block[(ShadingFactorWords * sizeof(float))..].SequenceEqual(uploaded[(ShadingFactorWords * sizeof(float))..]);
}
