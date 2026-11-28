using System.Numerics;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics;

/// <summary>Per-vertex displacements blended by morph weights.</summary>
public sealed class MorphTarget
{
    /// <summary>Optional name (from <c>extras.targetNames</c> in glTF).</summary>
    public string? Name { get; set; }
    /// <summary>Position deltas.</summary>
    public Vector3[]? Positions { get; set; }
    /// <summary>Normal deltas.</summary>
    public Vector3[]? Normals { get; set; }
    /// <summary>Tangent deltas (xyz).</summary>
    public Vector3[]? Tangents { get; set; }
}
