using System.Numerics;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.Geometry;

public static partial class MeshBuilder
{
    // The 12 corners and 20 faces of an icosahedron (counter-clockwise seen from outside).
    private static readonly int[] IcosahedronFaces =
    [
        0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
        3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
    ];

    /// <summary>
    /// Geodesic sphere: an icosahedron whose triangles are split in four <paramref name="subdivisions"/> times and pushed
    /// onto the sphere, so the triangles are nearly equal everywhere (a UV sphere crowds them at the poles). It has
    /// 10 x 4^n + 2 distinct corners and 20 x 4^n triangles. UVs follow <see cref="Sphere"/> (U around from +Z towards
    /// +X, V from the top); corners on the seam and at the poles are duplicated so no triangle wraps, which puts the U of
    /// the seam's far side up to one triangle beyond 1 (use a repeating sampler). Unit normals and tangents.
    /// </summary>
    /// <param name="radius">Radius.</param>
    /// <param name="subdivisions">Splits (0 is the icosahedron; clamped to 7, 327,680 triangles).</param>
    /// <param name="material">Material.</param>
    public static MeshPrimitive Icosphere(float radius, int subdivisions = 3, Material? material = null)
    {
        subdivisions = Math.Clamp(subdivisions, 0, 7);
        var t = (1 + MathF.Sqrt(5)) / 2;
        var corners = new List<Vector3>
        {
            new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0), new(0, -1, t), new(0, 1, t),
            new(0, -1, -t), new(0, 1, -t), new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1),
        };
        for (var i = 0; i < corners.Count; i++) corners[i] = Vector3.Normalize(corners[i]);
        var faces = new List<int>(IcosahedronFaces);
        for (var level = 0; level < subdivisions; level++)
        {
            var middles = new Dictionary<long, int>();
            int Middle(int a, int b)
            {
                var key = (long)Math.Min(a, b) << 32 | (uint)Math.Max(a, b);
                if (middles.TryGetValue(key, out var index)) return index;
                corners.Add(Vector3.Normalize(corners[a] + corners[b]));
                return middles[key] = corners.Count - 1;
            }
            var next = new List<int>(faces.Count * 4);
            for (var f = 0; f < faces.Count; f += 3)
            {
                var (a, b, c) = (faces[f], faces[f + 1], faces[f + 2]);
                var (ab, bc, ca) = (Middle(a, b), Middle(b, c), Middle(c, a));
                next.AddRange([a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca]);
            }
            faces = next;
        }
        // One vertex per (corner, U): seam and pole corners get a copy per U the triangles around them need.
        var positions = new List<Vector3>();
        var normals = new List<Vector3>();
        var uvs = new List<Vector2>();
        var indices = new List<uint>(faces.Count);
        var vertices = new Dictionary<(int Corner, float U), uint>();
        Span<float> u = stackalloc float[3];
        for (var f = 0; f < faces.Count; f += 3)
        {
            float low = 1, high = 0;
            for (var k = 0; k < 3; k++)
            {
                u[k] = U(corners[faces[f + k]]);
                if (IsPole(corners[faces[f + k]])) continue;
                (low, high) = (MathF.Min(low, u[k]), MathF.Max(high, u[k]));
            }
            // Corners on both sides of the seam: the ones near 0 continue past 1.
            if (high - low > .5f)
                for (var k = 0; k < 3; k++) if (u[k] < .5f && !IsPole(corners[faces[f + k]])) u[k] += 1;
            // A pole has no longitude: it takes the mean U of the triangle's other two corners.
            for (var k = 0; k < 3; k++)
                if (IsPole(corners[faces[f + k]])) u[k] = (u[(k + 1) % 3] + u[(k + 2) % 3]) / 2;
            for (var k = 0; k < 3; k++)
            {
                var corner = faces[f + k];
                if (!vertices.TryGetValue((corner, u[k]), out var vertex))
                {
                    var n = corners[corner];
                    vertex = vertices[(corner, u[k])] = (uint)positions.Count;
                    positions.Add(n * radius);
                    normals.Add(n);
                    uvs.Add(new Vector2(u[k], MathF.Acos(Math.Clamp(n.Y, -1f, 1f)) / MathF.PI));
                }
                indices.Add(vertex);
            }
        }
        return Finish(positions, normals, uvs, indices, material);
    }

    // U of a direction as Sphere lays it out: the angle from +Z towards +X over a full turn, in [0, 1).
    private static float U(Vector3 n)
    {
        if (IsPole(n)) return 0;
        var u = MathF.Atan2(n.X, n.Z) / (2 * MathF.PI);
        return u < 0 ? u + 1 : u;
    }

    private static bool IsPole(Vector3 n) => MathF.Abs(n.X) < 1e-6f && MathF.Abs(n.Z) < 1e-6f;
}
