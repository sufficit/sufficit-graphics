using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.WebGpu;

/// <summary>Which parts never deform on the GPU, so their pipelines leave the deformation out of the vertex shader.</summary>
internal sealed partial class GpuResources
{
    // Per material id: whether it moved vertices when last seen (RefreshMaterials finds the edits).
    private readonly List<bool> _materialMoves = [];
    private readonly HashSet<Node> _swayingRoots = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// Finds the roots with a wind-driven part. A plant bends as one (PlantWind), so every part under such a
    /// root sways, including those whose own material has no wind response. Call it before the parts are rebuilt.
    /// </summary>
    internal void FindSwaying(IEnumerable<Node> nodes)
    {
        _swayingRoots.Clear();
        foreach (var node in nodes)
        {
            if (node.Mesh is not { } mesh) continue;
            foreach (var primitive in mesh.Primitives)
            {
                if (!(primitive.Material?.WindResponse > 0)) continue;
                _swayingRoots.Add(Root(node));
                break;
            }
        }
    }

    /// <summary>True when nothing can deform the part: no targets, skin, poses, wind, press or ground cover.</summary>
    internal bool IsStill(Node node, MeshPrimitive primitive, Material? material) =>
        primitive.Targets.Count == 0 && MorphOffset(primitive) < 0 && node.Skin is null && node.Instances?.Poses is null
        && !Moves(material) && !_swayingRoots.Contains(Root(node));

    /// <summary>A part under <paramref name="root"/> is driven by the wind (<see cref="FindSwaying"/>).</summary>
    internal bool Sways(Node root) => _swayingRoots.Contains(root);

    // Any non-zero value counts, as in the shader (a negative press response also reaches it).
    private static bool Moves(Material? material) =>
        material is not null && (material.WindResponse != 0 || material.PressResponse != 0 || material.GroundCoverRange != 0);

    private static Node Root(Node node)
    {
        while (node.Parent is { } parent) node = parent;
        return node;
    }
}
