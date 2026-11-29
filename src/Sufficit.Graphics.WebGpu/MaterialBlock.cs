using System.Numerics;
using System.Runtime.InteropServices;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.WebGpu;

/// <summary>Packs a <see cref="Material"/> into the 192-byte uniform read by the WGSL shader.</summary>
internal static class MaterialBlock
{
    internal const int Floats = 48;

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
        // Base colour UV transform as two rows of a 2x3 affine matrix (KHR_texture_transform order: T * R * S).
        var t = m.BaseColorTexture?.Transform ?? TextureTransform.Identity;
        var (sin, cos) = MathF.SinCos(t.Rotation);
        Set(data, 16, new Vector4(cos * t.Scale.X, sin * t.Scale.Y, t.Offset.X, 0));
        Set(data, 20, new Vector4(-sin * t.Scale.X, cos * t.Scale.Y, t.Offset.Y, 0));
        Set(data, 24, new Vector4(Has(m.BaseColorTexture), Has(m.MetallicRoughnessTexture), Has(m.NormalTexture), Has(m.OcclusionTexture)));
        Set(data, 28, new Vector4(Has(m.EmissiveTexture), m.Porosity, m.ThicknessFactor, 0));
        Set(data, 32, new Vector4(m.ClearcoatFactor, m.ClearcoatRoughnessFactor, m.Ior, m.SpecularFactor));
        Set(data, 36, new Vector4(m.SpecularColorFactor, m.TransmissionFactor));
        Set(data, 40, new Vector4(m.SheenColorFactor, m.SheenRoughnessFactor));
        Set(data, 44, new Vector4(m.AttenuationColor, float.IsFinite(m.AttenuationDistance) ? m.AttenuationDistance : 1e30f));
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
