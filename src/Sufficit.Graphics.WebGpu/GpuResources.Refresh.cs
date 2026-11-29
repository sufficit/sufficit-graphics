using System.Runtime.InteropServices;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.WebGpu;

internal sealed partial class GpuResources
{
    /// <summary>Ids of materials whose uniform or textures changed since the renderer last took them.</summary>
    internal List<int> ChangedMaterials { get; } = [];

    /// <summary>
    /// Compares every registered material with what was uploaded and records the ones edited since (colour, factors,
    /// textures, alpha mode). Returns true when any changed. No allocation while nothing changes.
    /// </summary>
    internal bool RefreshMaterials()
    {
        Span<float> block = stackalloc float[MaterialBlock.Floats];
        Span<int> textures = stackalloc int[5];
        var changed = false;
        for (var id = 0; id < _materialSources.Count; id++)
        {
            if (_materialSources[id] is not { } material) continue;
            block.Clear();
            MaterialBlock.Write(material, block);
            var upload = Materials[id];
            var same = MemoryMarshal.AsBytes(block).SequenceEqual(upload.Uniform);
            for (var slot = 0; slot < textures.Length; slot++)
            {
                textures[slot] = MaterialBlock.Slot(material, slot) is { } reference && !reference.Texture.Image.Data.IsEmpty ? TextureId(reference.Texture, slot is 0 or 4) : -1;
                same &= textures[slot] == upload.Textures[slot];
            }
            if (same) continue;
            Materials[id] = new MaterialUpload(MemoryMarshal.AsBytes(block).ToArray(), textures.ToArray());
            if (!ChangedMaterials.Contains(id)) ChangedMaterials.Add(id);
            changed = true;
        }
        return changed;
    }
}
