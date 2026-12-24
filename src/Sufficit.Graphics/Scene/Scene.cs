using Sufficit.Graphics.Animation;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics;

/// <summary>Root container of a scene or an imported asset.</summary>
public sealed partial class Scene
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
    /// <summary>Weather and atmosphere (wind, rain, wetness, fog).</summary>
    public Effects.Weather Weather { get; } = new();
    /// <summary>Loads flattening grass and similar materials; renderers read the first <see cref="Effects.GroundPress.Max"/>.</summary>
    public List<Effects.GroundPress> Presses { get; } = [];
    /// <summary>Centre of the ground cover range (<see cref="Assets.Material.GroundCoverRange"/>); null follows the camera.</summary>
    public System.Numerics.Vector3? GroundCoverCenter { get; set; }
    /// <summary>Water surfaces drawn by renderers that support them.</summary>
    public List<Effects.WaterSurface> Water { get; } = [];
    /// <summary>Points of interest anchored to the model (hotspots), projected by <see cref="AnnotationLayout"/>.</summary>
    public List<Annotation> Annotations { get; } = [];
    /// <summary>
    /// What the reader noticed while loading the asset (ignored or required extensions, derived normals and tangents, KTX2
    /// textures, decoded compressed geometry). Renderers report them as diagnostics when the scene is loaded.
    /// </summary>
    public List<AssetNote> LoadNotes { get; } = [];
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

    /// <summary>World-space bounds of visible meshes in the current pose (skinned meshes are deformed on the CPU).</summary>
    public BoundingBox ComputeBounds()
    {
        var box = BoundingBox.Empty;
        foreach (var node in Traverse())
        {
            if (node.Mesh is not { } mesh || !node.Visible) continue;
            var world = node.WorldMatrix;
            if (node.Instances is { } instances)
            {
                var local = instances.Poses is { Bounds.IsEmpty: false } poses ? poses.Bounds : mesh.Bounds;
                for (var i = 0; i < instances.Count; i++)
                    if (instances.IsVisible(i)) box = box.Include(local.Transform(instances.Matrix(i) * world));
                continue;
            }
            if (node.Skin is not { Joints.Count: > 0 } skin)
            {
                box = box.Include(mesh.Bounds.Transform(world));
                continue;
            }
            var joints = new System.Numerics.Matrix4x4[skin.Joints.Count];
            skin.ComputeJointMatrices(node, joints);
            foreach (var primitive in mesh.Primitives)
            {
                if (primitive.Joints is null || primitive.Weights is null) { box = box.Include(primitive.Bounds.Transform(world)); continue; }
                var posed = new System.Numerics.Vector3[primitive.VertexCount];
                Skin.Deform(primitive, joints, posed);
                box = box.Include(BoundingBox.FromPoints(posed).Transform(world));
            }
        }
        return box;
    }

    /// <summary>Total triangle count of meshes attached to nodes (each instance counts).</summary>
    public long CountTriangles() => Traverse().Where(n => n.Mesh is not null)
        .Sum(n => (n.Instances?.Count ?? 1) * n.Mesh!.Primitives.Where(p => p.Topology is PrimitiveTopology.Triangles or PrimitiveTopology.TriangleStrip or PrimitiveTopology.TriangleFan)
            .Sum(p => (long)p.GetTriangleIndices().Length / 3));
}
