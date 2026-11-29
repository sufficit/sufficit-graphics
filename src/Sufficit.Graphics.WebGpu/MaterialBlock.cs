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
    /// <summary>Texture slots in shader order: the five core maps first.</summary>
    internal const int SlotCount = 5;
    /// <summary>First float of the slot table.</summary>
    internal const int SlotTable = 64;
    internal const int Floats = SlotTable + SlotCount * 8;

    internal static byte[] Build(Material? material)
    {
        var data = new float[Floats];
        Write(material ?? new Material { BaseColorFactor = new(.8f, .8f, .8f, 1), MetallicFactor = 0, RoughnessFactor = .8f }, data);
        return MemoryMarshal.AsBytes(data.AsSpan()).ToArray();
    }

    /// <summary>Writes the uniform of <paramref name="m"/> into <paramref name="data"/> (<see cref="Floats"/> values).</summary>
    internal static void Write(Material m, Span<float> data)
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
        for (var slot = 0; slot < SlotCount; slot++)
        {
            var reference = Slot(m, slot);
            WriteSlot(data, slot, reference, Has(reference));
        }
    }

    // One slot entry: the UV transform as two rows of a 2x3 affine matrix (KHR_texture_transform order T * R * S), the
    // UV set in the first row's w and the texture unit (core slots: 1 when bound) in the second row's w.
    private static void WriteSlot(Span<float> data, int slot, TextureReference? reference, float unit)
    {
        var t = reference?.Transform ?? TextureTransform.Identity;
        var (sin, cos) = MathF.SinCos(t.Rotation);
        var offset = SlotTable + slot * 8;
        Set(data, offset, new Vector4(cos * t.Scale.X, sin * t.Scale.Y, t.Offset.X, Math.Min(reference?.TexCoord ?? 0, 1)));
        Set(data, offset + 4, new Vector4(-sin * t.Scale.X, cos * t.Scale.Y, t.Offset.Y, unit));
    }

    /// <summary>One texture slot in shader binding order (see <see cref="Slots"/>), without allocating.</summary>
    internal static TextureReference? Slot(Material m, int slot) => slot switch
    {
        0 => m.BaseColorTexture, 1 => m.MetallicRoughnessTexture, 2 => m.NormalTexture, 3 => m.OcclusionTexture, _ => m.EmissiveTexture
    };

    /// <summary>The five texture slots in shader binding order.</summary>
    internal static TextureReference?[] Slots(Material? m) =>
        [m?.BaseColorTexture, m?.MetallicRoughnessTexture, m?.NormalTexture, m?.OcclusionTexture, m?.EmissiveTexture];

    private static float Has(TextureReference? reference) => reference is null || reference.Texture.Image.Data.IsEmpty ? 0 : 1;

    private static void Set(Span<float> data, int offset, Vector4 v) => (data[offset], data[offset + 1], data[offset + 2], data[offset + 3]) = (v.X, v.Y, v.Z, v.W);
}
