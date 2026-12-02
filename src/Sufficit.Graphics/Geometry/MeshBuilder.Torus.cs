using System.Numerics;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.Geometry;

public static partial class MeshBuilder
{
    /// <summary>
    /// Torus around +Y, centred on the origin: a tube of radius <paramref name="tubeRadius"/> whose centre runs on a circle
    /// of radius <paramref name="radius"/> in the XZ plane. U goes around the ring from +Z towards +X, V around the tube from
    /// its outer equator over the top. Seams are duplicated; unit normals and tangents.
    /// </summary>
    /// <param name="radius">Distance from the centre to the middle of the tube.</param>
    /// <param name="tubeRadius">Radius of the tube.</param>
    /// <param name="segments">Segments around the ring (at least 3).</param>
    /// <param name="tubeSegments">Segments around the tube (at least 3).</param>
    /// <param name="material">Material.</param>
    public static MeshPrimitive Torus(float radius, float tubeRadius, int segments = 48, int tubeSegments = 24, Material? material = null)
    {
        segments = Math.Clamp(segments, 3, 4096);
        tubeSegments = Math.Clamp(tubeSegments, 3, 4096);
        var count = (segments + 1) * (tubeSegments + 1);
        var positions = new List<Vector3>(count);
        var normals = new List<Vector3>(count);
        var uvs = new List<Vector2>(count);
        for (var j = 0; j <= tubeSegments; j++)
        {
            var phi = 2 * MathF.PI * (j % tubeSegments) / tubeSegments;
            for (var i = 0; i <= segments; i++)
            {
                var around = Around(i, segments);
                var normal = Vector3.Normalize(around * MathF.Cos(phi) + Vector3.UnitY * MathF.Sin(phi));
                positions.Add(around * radius + normal * tubeRadius);
                normals.Add(normal);
                uvs.Add(new Vector2((float)i / segments, (float)j / tubeSegments));
            }
        }
        var indices = new List<uint>(segments * tubeSegments * 6);
        var stride = (uint)(segments + 1);
        for (uint j = 0; j < tubeSegments; j++)
            for (uint i = 0; i < segments; i++)
            {
                var a = j * stride + i;
                var b = a + stride;
                indices.AddRange([a, a + 1, b, a + 1, b + 1, b]);
            }
        return Finish(positions, normals, uvs, indices, material);
    }
}
