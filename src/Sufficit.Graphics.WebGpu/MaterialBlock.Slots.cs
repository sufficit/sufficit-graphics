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

    /// <summary>One texture slot in shader order, without allocating.</summary>
    internal static TextureReference? Slot(Material m, int slot) => slot switch
    {
        0 => m.BaseColorTexture, 1 => m.MetallicRoughnessTexture, 2 => m.NormalTexture, 3 => m.OcclusionTexture, 4 => m.EmissiveTexture,
        5 => m.TransmissionTexture, 6 => m.ThicknessTexture, 7 => m.SpecularTexture, 8 => m.SpecularColorTexture,
        9 => m.ClearcoatTexture, 10 => m.ClearcoatRoughnessTexture, 11 => m.ClearcoatNormalTexture,
        12 => m.SheenColorTexture, 13 => m.SheenRoughnessTexture, 14 => m.IridescenceTexture, 15 => m.IridescenceThicknessTexture,
        16 => m.AnisotropyTexture, 17 => m.GlossinessTexture, 18 => m.DiffuseTransmissionTexture, 19 => m.DiffuseTransmissionColorTexture,
        _ => null
    };

    // Colour encoding a slot needs: 1 sRGB (colours), 2 linear (data), 0 either (only alpha is read).
    private static int Encoding(int slot) => slot switch
    {
        0 or 4 or 8 or 12 or 19 => 1,
        7 or 13 or 17 or 18 => 0,
        _ => 2
    };

    /// <summary>True when the core slot's texture is uploaded as sRGB.</summary>
    internal static bool CoreSrgb(int slot) => Encoding(slot) == 1;

    /// <summary>
    /// Shares the extension slots' textures among <see cref="UnitCount"/> units: slots reading the same texture with a
    /// compatible encoding share one unit (glTF packs clear coat strength and roughness, or sheen colour and roughness,
    /// in one image). Slots beyond the budget get -1 and read as untextured. Returns the number of units used;
    /// <paramref name="unitSlot"/> holds each unit's first slot and <paramref name="unitNeed"/> its encoding.
    /// </summary>
    internal static int AssignUnits(Material m, Span<int> slotUnit, Span<int> unitSlot, Span<int> unitNeed)
    {
        var count = 0;
        for (var slot = 0; slot < SlotCount; slot++)
        {
            slotUnit[slot] = -1;
            if (slot < CoreSlots || Slot(m, slot) is not { } reference || reference.Texture.Image.Data.IsEmpty) continue;
            var need = Encoding(slot);
            for (var u = 0; u < count && slotUnit[slot] < 0; u++)
            {
                if (!ReferenceEquals(Slot(m, unitSlot[u])!.Texture, reference.Texture)) continue;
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
}
