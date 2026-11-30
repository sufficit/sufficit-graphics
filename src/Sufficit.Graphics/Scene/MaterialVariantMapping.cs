using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics;

/// <summary>
/// One entry of a primitive's <c>KHR_materials_variants</c> mappings: the material the primitive uses while any of
/// <see cref="Variants"/> is selected (indices into <see cref="Scene.MaterialVariants"/>).
/// </summary>
public sealed class MaterialVariantMapping
{
    /// <summary>Creates a mapping of <paramref name="material"/> to <paramref name="variants"/>.</summary>
    public MaterialVariantMapping(Material material, params IEnumerable<int> variants)
    {
        ArgumentNullException.ThrowIfNull(material);
        Material = material;
        Variants = [.. variants];
    }

    /// <summary>Material drawn while one of <see cref="Variants"/> is selected.</summary>
    public Material Material { get; set; }

    /// <summary>Indices into <see cref="Scene.MaterialVariants"/>.</summary>
    public List<int> Variants { get; }

    /// <summary>Optional name of the mapping (the glTF <c>name</c> property).</summary>
    public string? Name { get; set; }
}
