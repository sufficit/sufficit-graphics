using System.Numerics;

namespace Sufficit.Graphics;

/// <summary>
/// A point of interest anchored to the model (a hotspot): a position in the space of <see cref="Node"/> that follows it
/// when it moves. Renderers project it to the view every frame (<see cref="AnnotationLayout"/>) so applications can
/// place HTML or UI over it, and hide it when it faces away or is behind the model.
/// </summary>
public sealed class Annotation
{
    /// <summary>Creates an annotation at <paramref name="position"/> in the space of <paramref name="node"/> (world space when null).</summary>
    public Annotation(string? name, Vector3 position, Node? node = null, Vector3? normal = null)
    {
        (Name, Position, Node, Normal) = (name, position, node, normal);
    }

    /// <summary>Optional name or identifier.</summary>
    public string? Name { get; set; }

    /// <summary>Node the annotation follows; null anchors it in world space.</summary>
    public Node? Node { get; set; }

    /// <summary>
    /// Instance of <see cref="Node"/> the annotation follows (an index in <see cref="Node.Instances"/>), or -1 for the
    /// node itself.
    /// </summary>
    public int Instance { get; set; } = -1;

    /// <summary>Anchor position in the space of <see cref="Node"/> (of its <see cref="Instance"/> when set).</summary>
    public Vector3 Position { get; set; }

    /// <summary>
    /// Outward surface normal at the anchor in the space of <see cref="Node"/>, or null. With a normal, the annotation
    /// is hidden while it faces away from the camera, which costs a dot product per frame.
    /// </summary>
    public Vector3? Normal { get; set; }

    /// <summary>
    /// Hide the annotation while scene geometry lies between the camera and the anchor (a segment test against the C#
    /// scene, spread over frames; see <see cref="AnnotationLayout.OcclusionTestsPerFrame"/>). Default true.
    /// </summary>
    public bool Occlude { get; set; } = true;

    /// <summary>Hidden annotations are not projected and never shown.</summary>
    public bool Visible { get; set; } = true;

    /// <summary>Free-form application data (the label, a product option, a link).</summary>
    public object? Tag { get; set; }

    /// <summary>World-space anchor in the current pose of <see cref="Node"/>.</summary>
    public Vector3 WorldPosition => Node is { } node ? Vector3.Transform(Position, node.InstanceWorldMatrix(Instance)) : Position;

    // World matrix of the anchor's space.
    internal Matrix4x4 AnchorMatrix => Node?.InstanceWorldMatrix(Instance) ?? Matrix4x4.Identity;

    /// <summary>
    /// Creates an annotation where a ray hit the scene, anchored to the node that was hit, with the hit normal (both
    /// converted to the node's space), so it follows the node; a hit on an instance anchors to that instance.
    /// </summary>
    public static Annotation FromHit(string? name, RayHit hit)
    {
        ArgumentNullException.ThrowIfNull(hit);
        var world = hit.Node.InstanceWorldMatrix(hit.Instance);
        if (!Matrix4x4.Invert(world, out var inverse)) return new Annotation(name, hit.Point, null, hit.Normal);
        // Points go through the inverse; normals through the transpose of the world matrix (row-vector convention).
        var normal = Vector3.TransformNormal(hit.Normal, Matrix4x4.Transpose(world));
        return new Annotation(name, Vector3.Transform(hit.Point, inverse), hit.Node,
            normal.LengthSquared() > 0 ? Vector3.Normalize(normal) : null) { Instance = hit.Instance };
    }
}
