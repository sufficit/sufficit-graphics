using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics;

/// <summary>A set of primitives instanced by one or more nodes.</summary>
public sealed class Mesh
{
    /// <summary>Optional name.</summary>
    public string? Name { get; set; }
    /// <summary>Primitives.</summary>
    public List<MeshPrimitive> Primitives { get; } = [];
    /// <summary>Default morph weights.</summary>
    public float[] MorphWeights { get; set; } = [];

    /// <summary>Union of the primitive bounds.</summary>
    public BoundingBox Bounds
    {
        get
        {
            var box = BoundingBox.Empty;
            foreach (var primitive in Primitives) box = box.Include(primitive.Bounds);
            return box;
        }
    }
}
