namespace Sufficit.Graphics;

public sealed partial class Scene
{
    /// <summary>
    /// Names of the material variants (<c>KHR_materials_variants</c>), for example the colours of a product. Primitives
    /// map them to materials in <see cref="MeshPrimitive.VariantMappings"/>.
    /// </summary>
    public List<string> MaterialVariants { get; } = [];

    /// <summary>Index of the selected material variant, or null while every primitive shows its default material.</summary>
    public int? ActiveVariant { get; private set; }

    /// <summary>
    /// Shows the material variant at <paramref name="index"/> on every primitive that maps it; the others show their
    /// default material. Switching only reassigns <see cref="MeshPrimitive.Material"/>: no geometry is uploaded again,
    /// and renderers keep the materials of every variant resident, so switching back and forth uploads nothing.
    /// </summary>
    /// <param name="index">Index into <see cref="MaterialVariants"/>.</param>
    /// <returns>The number of primitives whose material changed.</returns>
    public int SelectVariant(int index)
    {
        if (index < 0 || index >= MaterialVariants.Count)
            throw new ArgumentOutOfRangeException(nameof(index), index, $"The scene has {MaterialVariants.Count} material variants.");
        return Apply(index);
    }

    /// <summary>
    /// Shows the material variant named <paramref name="name"/> (ordinal, case-insensitive), or every default material
    /// when <paramref name="name"/> is null. Returns false, changing nothing, when no variant has that name.
    /// </summary>
    /// <param name="name">Variant name, or null for the defaults.</param>
    public bool SelectVariant(string? name)
    {
        if (name is null)
        {
            ResetVariant();
            return true;
        }
        var index = MaterialVariants.FindIndex(v => string.Equals(v, name, StringComparison.OrdinalIgnoreCase));
        if (index < 0) return false;
        Apply(index);
        return true;
    }

    /// <summary>Restores the default material of every primitive.</summary>
    /// <returns>The number of primitives whose material changed.</returns>
    public int ResetVariant() => Apply(null);

    private int Apply(int? variant)
    {
        var changed = 0;
        foreach (var mesh in VariantMeshes())
            foreach (var primitive in mesh.Primitives)
                if (primitive.ApplyVariant(variant)) changed++;
        ActiveVariant = variant;
        return changed;
    }

    // Meshes of the scene list and of the node graph, each once (scenes built in code often fill only the graph).
    private IEnumerable<Mesh> VariantMeshes()
    {
        var seen = new HashSet<Mesh>(ReferenceEqualityComparer.Instance);
        foreach (var mesh in Meshes)
            if (seen.Add(mesh)) yield return mesh;
        foreach (var node in Traverse())
            if (node.Mesh is { } mesh && seen.Add(mesh)) yield return mesh;
    }
}
