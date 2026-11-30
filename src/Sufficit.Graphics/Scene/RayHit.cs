using System.Numerics;

namespace Sufficit.Graphics;

/// <summary>Closest surface found by a scene ray cast.</summary>
/// <param name="Node">Node that draws the mesh.</param>
/// <param name="Primitive">Primitive that was hit.</param>
/// <param name="Triangle">Index of the triangle inside the primitive (triangle-list order).</param>
/// <param name="Distance">Distance from the ray origin in world units.</param>
/// <param name="Point">World-space hit point.</param>
/// <param name="Normal">World-space unit normal of the triangle, facing the ray origin.</param>
/// <param name="Instance">Index in <see cref="Node.Instances"/> of the copy that was hit, or -1 for a node without instances.</param>
public sealed record RayHit(Node Node, MeshPrimitive Primitive, int Triangle, float Distance, Vector3 Point, Vector3 Normal, int Instance = -1);
