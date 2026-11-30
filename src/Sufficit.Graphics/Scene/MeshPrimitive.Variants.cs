using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics;

public sealed partial class MeshPrimitive
{
    private Material? _defaultMaterial;
    private bool _variantApplied;

    /// <summary>
    /// Materials used by material variants (<c>KHR_materials_variants</c>). Variants that no mapping lists keep
    /// <see cref="DefaultMaterial"/>. Select variants through <see cref="Scene.SelectVariant(int)"/>.
    /// </summary>
    public List<MaterialVariantMapping> VariantMappings { get; } = [];

    /// <summary>
    /// The material of the asset without any variant: <see cref="Material"/> while no variant is applied, otherwise the
    /// material it had before the first one was. Writers store this one as the glTF <c>material</c>.
    /// </summary>
    public Material? DefaultMaterial => _variantApplied ? _defaultMaterial : Material;

    /// <summary>Material this primitive draws for <paramref name="variant"/> (null: the default material).</summary>
    /// <param name="variant">Index into <see cref="Scene.MaterialVariants"/>, or null for the default.</param>
    public Material? MaterialFor(int? variant)
    {
        if (variant is { } index)
            foreach (var mapping in VariantMappings)
                if (mapping.Variants.Contains(index)) return mapping.Material;
        return DefaultMaterial;
    }

    /// <summary>
    /// Assigns the material of <paramref name="variant"/> to <see cref="Material"/>, remembering the default the first
    /// time; null restores the default. Only the material reference changes: renderers keep the geometry they uploaded.
    /// A material assigned directly while a variant is applied is replaced by the next selection.
    /// </summary>
    /// <param name="variant">Index into <see cref="Scene.MaterialVariants"/>, or null for the default.</param>
    /// <returns>True when <see cref="Material"/> changed.</returns>
    public bool ApplyVariant(int? variant)
    {
        if (VariantMappings.Count == 0 && !_variantApplied) return false;
        var material = MaterialFor(variant);
        if (variant is null) (_variantApplied, _defaultMaterial) = (false, null);
        else if (!_variantApplied) (_variantApplied, _defaultMaterial) = (true, Material);
        if (ReferenceEquals(material, Material)) return false;
        Material = material;
        return true;
    }
}
