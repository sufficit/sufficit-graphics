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
    /// textures, alpha mode). Returns true when any changed. No allocation while nothing changes.
    /// </summary>
    internal bool RefreshMaterials()
    {
        // Reused buffers instead of stackalloc: the browser runtime corrupted the block written under nested stackallocs,
        // so every frame re-uploaded materials with broken texture transforms (TextureTransformMultiTest).
        Span<float> block = _refreshBlock;
        Span<int> textures = _refreshTextures;
        var changed = false;
        for (var id = 0; id < _materialSources.Count; id++)
        {
            if (_materialSources[id] is not { } material) continue;
            block.Clear();
            MaterialBlock.Write(material, block, Terrain);
            var upload = Materials[id];
            var same = MemoryMarshal.AsBytes(block).SequenceEqual(upload.Uniform);
            FillTextureIds(material, textures);
            same &= textures.SequenceEqual(upload.Textures);
            if (same) continue;
            Materials[id] = new MaterialUpload(MemoryMarshal.AsBytes(block).ToArray(), textures.ToArray());
            if (!ChangedMaterials.Contains(id)) ChangedMaterials.Add(id);
            changed = true;
        }
        return changed;
    }
}
