using System.Numerics;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// What <c>&lt;SceneInspector&gt;</c> shows and does, in plain C#: the node rows of the tree (with collapsed branches and
/// a row limit), the selection and its highlight, and the scene's materials. The highlight assigns each primitive of the
/// selected node an emissive <see cref="Material.Clone"/> without its emissive map (the live scene uploads it like any
/// edit; the textures are shared, and the original may be released meanwhile and uploaded again) and puts the original
/// back only where the clone is still assigned, so a variant chosen meanwhile is kept.
/// </summary>
internal sealed partial class SceneInspection(Scene scene)
{
    /// <summary>Emissive colour of the highlight (linear).</summary>
    internal static readonly Vector3 HighlightColor = new(.6f, .22f, .02f);

    // Primitive -> (material before the highlight, the clone assigned).
    private readonly Dictionary<MeshPrimitive, (Material? Original, Material Clone)> _highlighted = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<Node> _expanded = new(ReferenceEqualityComparer.Instance);

    internal Scene Scene { get; } = scene;

    /// <summary>The selected node, or null.</summary>
    internal Node? Selected { get; private set; }

    /// <summary>Highlight the selected node's parts with an emissive clone of their material.</summary>
    internal bool Highlight { get; set; } = true;

    /// <summary>Selects <paramref name="node"/> (null clears), moving the highlight; its ancestors are expanded so the row shows.</summary>
    internal void Select(Node? node)
    {
        Unhighlight();
        Selected = node;
        for (var parent = node?.Parent; parent is not null; parent = parent.Parent) _expanded.Add(parent);
        if (!Highlight || node?.Mesh is not { } mesh) return;
        foreach (var primitive in mesh.Primitives)
        {
            if (_highlighted.ContainsKey(primitive)) continue;
            var original = primitive.Material;
            var clone = (original ?? new Material()).Clone();
            clone.Name = $"{original?.Name ?? "default"} (selected)";
            // Without its emissive map: the map would multiply the highlight away where it is dark.
            (clone.EmissiveFactor, clone.EmissiveStrength, clone.EmissiveTexture) = (HighlightColor, 1, null);
            _highlighted[primitive] = (original, clone);
            primitive.Material = clone;
        }
    }

    /// <summary>Puts back the materials the highlight replaced (where the clone is still assigned).</summary>
    internal void Unhighlight()
    {
        foreach (var (primitive, (original, clone)) in _highlighted)
            if (ReferenceEquals(primitive.Material, clone)) primitive.Material = original;
        _highlighted.Clear();
    }

    /// <summary>Runs <paramref name="change"/> (a variant switch) without the highlight, then highlights the selection again.</summary>
    internal void WithoutHighlight(Action change)
    {
        Unhighlight();
        change();
        Select(Selected);
    }

    /// <summary>The material a primitive shows without the highlight.</summary>
    internal Material? Unhighlighted(MeshPrimitive primitive) =>
        _highlighted.TryGetValue(primitive, out var entry) && ReferenceEquals(primitive.Material, entry.Clone) ? entry.Original : primitive.Material;

    internal bool IsExpanded(Node node) => _expanded.Contains(node);

    internal void Toggle(Node node)
    {
        if (!_expanded.Remove(node)) _expanded.Add(node);
    }

    /// <summary>
    /// Tree rows in display order: every root, and the children of expanded nodes, depth first, at most
    /// <paramref name="limit"/> rows. <paramref name="hidden"/> counts the rows left out by the limit.
    /// </summary>
    internal List<(Node Node, int Depth)> Rows(int limit, out int hidden)
    {
        var rows = new List<(Node, int)>();
        hidden = 0;
        var stack = new Stack<(Node, int)>();
        for (var i = Scene.Nodes.Count - 1; i >= 0; i--) stack.Push((Scene.Nodes[i], 0));
        while (stack.Count > 0)
        {
            var (node, depth) = stack.Pop();
            if (rows.Count >= limit) { hidden++; continue; }
            rows.Add((node, depth));
            if (!_expanded.Contains(node)) continue;
            for (var i = node.Children.Count - 1; i >= 0; i--) stack.Push((node.Children[i], depth + 1));
        }
        return rows;
    }

    /// <summary>
    /// The scene's materials: <see cref="Scene.Materials"/> and those of primitives and variant mappings, each once, without
    /// highlight clones.
    /// </summary>
    internal List<Material> Materials()
    {
        var seen = new HashSet<Material>(ReferenceEqualityComparer.Instance);
        var list = new List<Material>();
        void Add(Material? material)
        {
            if (material is not null && seen.Add(material)) list.Add(material);
        }
        foreach (var material in Scene.Materials) Add(material);
        foreach (var node in Scene.Traverse())
            foreach (var primitive in node.Mesh?.Primitives ?? [])
            {
                Add(Unhighlighted(primitive));
                foreach (var mapping in primitive.VariantMappings) Add(mapping.Material);
            }
        return list;
    }

    /// <summary>Nodes that carry a light.</summary>
    internal IEnumerable<Node> Lights() => Scene.Traverse().Where(n => n.Light is not null);
}
