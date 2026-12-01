using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.WebGpu;

internal static partial class MaterialBlock
{
    /// <summary>Core slots, each with its own binding: base colour, metallic-roughness, normal, occlusion, emissive.</summary>
    internal const int CoreSlots = 5;
    /// <summary>
    /// Texture units shared by the extension slots: WebGPU guarantees 16 sampled textures per stage, the scene's group 0
    /// takes six and the core slots five.
    /// </summary>
    internal const int UnitCount = 5;

    /// <summary>
    /// One texture slot in shader order, without allocating (a terrain material maps its layers, see <see cref="TerrainSlot"/>;
    /// below <see cref="TerrainQuality.High"/> its normal map slots are empty).
    /// </summary>
    internal static TextureReference? Slot(Material m, int slot, TerrainQuality quality = TerrainQuality.High) =>
        m.Terrain is { } terrain ? TerrainSlot(terrain, slot, quality == TerrainQuality.High) : slot switch
    {
        0 => m.BaseColorTexture, 1 => m.MetallicRoughnessTexture, 2 => m.NormalTexture, 3 => m.OcclusionTexture, 4 => m.EmissiveTexture,
        5 => m.TransmissionTexture, 6 => m.ThicknessTexture, 7 => m.SpecularTexture, 8 => m.SpecularColorTexture,
        9 => m.ClearcoatTexture, 10 => m.ClearcoatRoughnessTexture, 11 => m.ClearcoatNormalTexture,
        12 => m.SheenColorTexture, 13 => m.SheenRoughnessTexture, 14 => m.IridescenceTexture, 15 => m.IridescenceThicknessTexture,
        16 => m.AnisotropyTexture, 17 => m.GlossinessTexture, 18 => m.DiffuseTransmissionTexture, 19 => m.DiffuseTransmissionColorTexture,
        _ => null
    };

    // Colour encoding a slot needs: 1 sRGB (colours), 2 linear (data), 0 either (only alpha is read). Terrain: base colours
    // sRGB, normals and the splat linear.
    private static int Encoding(Material m, int slot) => m.Terrain is not null ? (slot < TerrainLayers.MaxLayers ? 1 : 2) : slot switch
    {
        0 or 4 or 8 or 12 or 19 => 1,
        7 or 13 or 17 or 18 => 0,
        _ => 2
    };

    /// <summary>True when the core slot's texture is uploaded as sRGB.</summary>
    internal static bool CoreSrgb(Material m, int slot) => Encoding(m, slot) == 1;

    /// <summary>
    /// Shares the extension slots' textures among <see cref="UnitCount"/> units: slots reading the same texture with a
    /// compatible encoding share one unit (glTF packs clear coat strength and roughness, or sheen colour and roughness,
    /// in one image). Slots beyond the budget get -1 and read as untextured. Returns the number of units used;
    /// <paramref name="unitSlot"/> holds each unit's first slot and <paramref name="unitNeed"/> its encoding.
    /// </summary>
    internal static int AssignUnits(Material m, Span<int> slotUnit, Span<int> unitSlot, Span<int> unitNeed, TerrainQuality quality = TerrainQuality.High)
    {
        var count = 0;
        for (var slot = 0; slot < SlotCount; slot++)
        {
            slotUnit[slot] = -1;
            if (slot < CoreSlots || Slot(m, slot, quality) is not { } reference || reference.Texture.Image.Data.IsEmpty) continue;
            var need = Encoding(m, slot);
            for (var u = 0; u < count && slotUnit[slot] < 0; u++)
            {
                if (!ReferenceEquals(Slot(m, unitSlot[u], quality)!.Texture, reference.Texture)) continue;
                if (unitNeed[u] != 0 && need != 0 && unitNeed[u] != need) continue;
                if (unitNeed[u] == 0) unitNeed[u] = need;
                slotUnit[slot] = u;
            }
            if (slotUnit[slot] >= 0 || count == UnitCount) continue;
            unitSlot[count] = slot;
            unitNeed[count] = need;
            slotUnit[slot] = count++;
        }
        return count;
    }

    /// <summary>
    /// Shader slots of a terrain material (C30). The texels of these slots are sampled by the standard fragment code
    /// anyway, and their own uses are neutral for a terrain material (factors and flags are zero), so the terrain path reads
    /// them without a single extra texture sample: base colours of layers 0 to 3 in the core slots 0 to 3 (sharing the core
    /// sampler), the normal of layer 0 in core slot 4, the normals of layers 1 to 3 in the extension slots 5, 6 and 9 and the
    /// splat in slot 12 (sheen colour), each with its own unit and sampler.
    /// </summary>
    internal static readonly int[] TerrainNormalSlots = [4, 5, 6, 9];

    /// <summary>The extension slot of the terrain splat.</summary>
    internal const int TerrainSplatSlot = 12;

    internal static TextureReference? TerrainSlot(TerrainLayers terrain, int slot, bool normals = true)
    {
        if (slot == TerrainSplatSlot) return terrain.Splat;
        var count = Math.Min(terrain.Layers.Count, TerrainLayers.MaxLayers);
        if (slot < TerrainLayers.MaxLayers) return slot < count ? terrain.Layers[slot].BaseColor : null;
        if (!normals) return null;
        for (var layer = 0; layer < count; layer++)
            if (TerrainNormalSlots[layer] == slot) return terrain.Layers[layer].Normal;
        return null;
    }

    /// <summary>The terrain layer whose textures a slot holds, or -1 (the splat and unused slots).</summary>
    internal static int TerrainLayerOf(int slot)
    {
        if (slot < TerrainLayers.MaxLayers) return slot;
        for (var layer = 0; layer < TerrainLayers.MaxLayers; layer++)
            if (TerrainNormalSlots[layer] == slot) return layer;
        return -1;
    }
}
