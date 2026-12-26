using System.Numerics;
using System.Runtime.InteropServices;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Packs a <see cref="Material"/> into the uniform read by the WGSL shader: factors in the first 64 floats, then one
/// 8-float entry per texture slot (<see cref="SlotTable"/>): the KHR_texture_transform rows, the UV set and the unit.
/// </summary>
internal static partial class MaterialBlock
{
    /// <summary>
    /// Texture slots in shader order: the five core maps, then the KHR extension maps (see <see cref="Slot"/>). Extension
    /// slots share <see cref="UnitCount"/> texture units, assigned per material by <see cref="AssignUnits"/>.
    /// </summary>
    internal const int SlotCount = 20;
    /// <summary>First float of the slot table.</summary>
    internal const int SlotTable = 64;
    /// <summary>First float of the terrain words (C30, <see cref="WriteTerrain"/>): nine vec4, zero for other materials.</summary>
    internal const int TerrainTable = SlotTable + SlotCount * 8;
    internal const int Floats = TerrainTable + 36;

    internal static byte[] Build(Material? material, TerrainQuality quality = TerrainQuality.High)
    {
        var data = new float[Floats];
        Write(material ?? new Material { BaseColorFactor = new(.8f, .8f, .8f, 1), MetallicFactor = 0, RoughnessFactor = .8f }, data, quality);
        return MemoryMarshal.AsBytes(data.AsSpan()).ToArray();
    }

    /// <summary>
    /// Writes the uniform of <paramref name="m"/> into <paramref name="data"/> (<see cref="Floats"/> values);
    /// <paramref name="quality"/> is the renderer's terrain quality (C31).
    /// </summary>
    internal static void Write(Material m, Span<float> data, TerrainQuality quality = TerrainQuality.High)
    {
        Set(data, 0, m.BaseColorFactor);
        Set(data, 4, new Vector4(m.EmissiveFactor * m.EmissiveStrength, 0));
        Set(data, 8, new Vector4(m.MetallicFactor, m.RoughnessFactor, m.NormalTexture?.Scale ?? 1, m.OcclusionTexture?.Scale ?? 1));
        Set(data, 12, new Vector4((float)m.AlphaMode, m.AlphaCutoff, m.Unlit ? 1 : 0, m.DoubleSided ? 1 : 0));
        Set(data, 24, new Vector4(Has(m.BaseColorTexture), Has(m.MetallicRoughnessTexture), Has(m.NormalTexture), Has(m.OcclusionTexture)));
        Set(data, 28, new Vector4(Has(m.EmissiveTexture), m.Porosity, m.ThicknessFactor, 0));
        Set(data, 32, new Vector4(m.ClearcoatFactor, m.ClearcoatRoughnessFactor, m.Ior, m.SpecularFactor));
        Set(data, 36, new Vector4(m.SpecularColorFactor, m.TransmissionFactor));
        Set(data, 40, new Vector4(m.SheenColorFactor, m.SheenRoughnessFactor));
        Set(data, 44, new Vector4(m.AttenuationColor, float.IsFinite(m.AttenuationDistance) ? m.AttenuationDistance : 1e30f));
        Set(data, 16, new Vector4(m.ClearcoatNormalTexture?.Scale ?? 1, m.Dispersion, 0, 0));
        var (sin, cos) = MathF.SinCos(m.AnisotropyRotation);
        Set(data, 20, new Vector4(m.AnisotropyStrength, cos, sin, 0));
        Set(data, 48, new Vector4(m.IridescenceFactor, m.IridescenceIor, m.IridescenceThicknessMinimum, m.IridescenceThicknessMaximum));
        Set(data, 52, new Vector4(m.DiffuseTransmissionColorFactor, Math.Clamp(m.DiffuseTransmissionFactor, 0, 1)));
        var scratch = Scratch.Get();
        AssignUnits(m, scratch.SlotUnit, scratch.UnitSlot, scratch.UnitNeed, quality);
        var slotUnit = scratch.SlotUnit;
        for (var slot = 0; slot < SlotCount; slot++)
        {
            var reference = Slot(m, slot, quality);
            WriteSlot(data, slot, reference, slot < CoreSlots ? Has(reference) : slotUnit[slot], TerrainScale(m, slot));
        }
        if (m.Terrain is { } terrain) WriteTerrain(terrain, data, quality);
        else data.Slice(TerrainTable, 36).Clear();
    }

    // A terrain layer's textures repeat Scale times across TEXCOORD_0: the scale goes into its slots' transforms.
    private static Vector2 TerrainScale(Material m, int slot) =>
        m.Terrain is { } terrain && TerrainLayerOf(slot) is var layer and >= 0 && layer < terrain.Layers.Count ? terrain.Layers[layer].Scale : Vector2.One;

    /// <summary>
    /// The terrain words: [0] layer count, height-blend depth, 1 with a splat, bit mask of layers with a base colour map;
    /// then per layer two vec4: colour and roughness; metallic, normal scale (0 without a normal map), height scale and
    /// offset. The core "has" flags of a terrain material stay zero, so the standard paths leave the layers' texels alone.
    /// Below <see cref="TerrainQuality.High"/> every normal scale is 0, and at <see cref="TerrainQuality.Low"/> the depth too,
    /// so pipelines that keep every feature bit (reflections) shade what the terrain pipelines do.
    /// </summary>
    private static void WriteTerrain(TerrainLayers terrain, Span<float> data, TerrainQuality quality)
    {
        Set(data, 24, Vector4.Zero);
        Set(data, 28, new Vector4(0, data[29], data[30], 0));
        var count = Math.Min(terrain.Layers.Count, TerrainLayers.MaxLayers);
        var albedo = 0;
        for (var i = 0; i < count; i++)
        {
            if (Has(terrain.Layers[i].BaseColor) > 0) albedo |= 1 << i;
            if (terrain.Layers[i].Detail) albedo |= 16 << i;
        }
        Set(data, TerrainTable, new Vector4(count, quality == TerrainQuality.Low ? 0 : Math.Max(0, terrain.HeightBlend), Has(terrain.Splat), albedo));
        for (var i = 0; i < TerrainLayers.MaxLayers; i++)
        {
            var row = TerrainTable + 4 + i * 8;
            if (i >= count)
            {
                data.Slice(row, 8).Clear();
                continue;
            }
            var layer = terrain.Layers[i];
            Set(data, row, new Vector4(layer.Color, Math.Clamp(layer.Roughness, 0, 1)));
            Set(data, row + 4, new Vector4(Math.Clamp(layer.Metallic, 0, 1), quality == TerrainQuality.High ? Has(layer.Normal) * (layer.Normal?.Scale ?? 1) : 0, layer.HeightScale, layer.HeightOffset));
        }
    }

    // One slot entry: the UV transform as two rows of a 2x3 affine matrix (KHR_texture_transform order T * R * S), the
    // UV set in the first row's w and the texture unit (core slots: 1 when bound) in the second row's w. Scalar stores
    // from locals: the browser runtime, once it compiled this hot path, copied the first lane into the third and fourth
    // when the row was built as a Vector4 from properties of the transform struct (see AGENTS.md, .NET pitfalls).
    private static void WriteSlot(Span<float> data, int slot, TextureReference? reference, float unit, Vector2 repeat)
    {
        var t = reference?.Transform ?? TextureTransform.Identity;
        Vector2 offset = t.Offset;
        Vector2 scale = t.Scale;
        var rotation = t.Rotation;
        var sin = MathF.Sin(rotation);
        var cos = MathF.Cos(rotation);
        float uvSet = Math.Min(reference?.TexCoord ?? 0, 1);
        var row = SlotTable + slot * 8;
        // T * R * S applied to the uv already repeated: each column scales by the repeat.
        data[row] = cos * scale.X * repeat.X;
        data[row + 1] = sin * scale.Y * repeat.Y;
        data[row + 2] = offset.X;
        data[row + 3] = uvSet;
        data[row + 4] = -sin * scale.X * repeat.X;
        data[row + 5] = cos * scale.Y * repeat.Y;
        data[row + 6] = offset.Y;
        data[row + 7] = unit;
    }

    internal static float Has(TextureReference? reference) => reference is null || reference.Texture.Image.Data.IsEmpty ? 0 : 1;

    // Plain stores: the browser runtime miscompiled the tuple form inside the per-frame refresh (stackalloc callers).
    private static void Set(Span<float> data, int offset, Vector4 v)
    {
        data[offset] = v.X;
        data[offset + 1] = v.Y;
        data[offset + 2] = v.Z;
        data[offset + 3] = v.W;
    }
}
