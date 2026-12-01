namespace Sufficit.Graphics.Animation;

/// <summary>A level of detail of a <see cref="SkinnedCrowd"/>: the node drawing one mesh, used from a distance on.</summary>
/// <param name="Node">The mesh node (its instances are the characters).</param>
/// <param name="FromDistance">Distance from the viewer in metres from which this mesh is drawn instead of the previous one.</param>
public sealed record CrowdLevel(Node Node, float FromDistance);
