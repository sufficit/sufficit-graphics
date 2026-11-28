using Sufficit.Graphics.Animation;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics;

/// <summary>Root container of a scene or an imported asset.</summary>
public sealed class Scene
{
    /// <summary>Optional name.</summary>
    public string? Name { get; set; }
    /// <summary>Root nodes.</summary>
    public List<Node> Nodes { get; } = [];
    /// <summary>Meshes, including those not attached to nodes.</summary>
    public List<Mesh> Meshes { get; } = [];
    /// <summary>Materials.</summary>
    public List<Material> Materials { get; } = [];
    /// <summary>Textures.</summary>
    public List<Texture> Textures { get; } = [];
    /// <summary>Images.</summary>
    public List<Image> Images { get; } = [];
    /// <summary>Skins.</summary>
    public List<Skin> Skins { get; } = [];
    /// <summary>Animation clips.</summary>
    public List<AnimationClip> Animations { get; } = [];
    /// <summary>Cameras.</summary>
    public List<Camera> Cameras { get; } = [];
    /// <summary>Lights.</summary>
    public List<Light> Lights { get; } = [];
    /// <summary>Metadata such as the generator or copyright.</summary>
    public Dictionary<string, string> Metadata { get; } = new(StringComparer.Ordinal);

    /// <summary>Adds a root node.</summary>
    public Node Add(Node node)
    {
        Nodes.Add(node);
        return node;
    }

    /// <summary>All nodes, depth first from each root.</summary>
    public IEnumerable<Node> Traverse() => Nodes.SelectMany(n => n.Traverse());

    /// <summary>First node with the given name.</summary>
    public Node? FindNode(string name) => Traverse().FirstOrDefault(n => n.Name == name);

    /// <summary>First clip with the given name (case-insensitive).</summary>
    public AnimationClip? FindAnimation(string name) =>
        Animations.FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>World-space bounds of visible meshes in the bind/rest pose.</summary>
    public BoundingBox ComputeBounds()
    {
        var box = BoundingBox.Empty;
        foreach (var node in Traverse())
            if (node.Mesh is { } mesh && node.Visible)
                box = box.Include(mesh.Bounds.Transform(node.Skin is null ? node.WorldMatrix : System.Numerics.Matrix4x4.Identity));
        return box;
    }

    /// <summary>Total triangle count of meshes attached to nodes.</summary>
    public long CountTriangles() => Traverse().Where(n => n.Mesh is not null)
        .Sum(n => n.Mesh!.Primitives.Where(p => p.Topology is PrimitiveTopology.Triangles or PrimitiveTopology.TriangleStrip or PrimitiveTopology.TriangleFan)
            .Sum(p => (long)p.GetTriangleIndices().Length / 3));
}
