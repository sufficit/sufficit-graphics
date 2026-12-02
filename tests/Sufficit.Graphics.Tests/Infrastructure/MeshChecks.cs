using System.Numerics;

namespace Sufficit.Graphics.Tests;

/// <summary>Geometric checks of procedural primitives: closed surfaces, outward winding, unit normals and tangents, enclosed volume.</summary>
internal static class MeshChecks
{
    /// <summary>
    /// Welds vertices at the same position (seams and caps duplicate them) and returns how many triangles use each
    /// undirected edge; a closed, manifold surface uses every edge exactly twice, once in each direction.
    /// </summary>
    internal static (int Open, int Unpaired, int Distinct) Edges(MeshPrimitive p)
    {
        var weld = new Dictionary<(int, int, int), int>();
        var ids = new int[p.VertexCount];
        for (var i = 0; i < ids.Length; i++)
        {
            var v = p.Positions[i];
            var key = ((int)MathF.Round(v.X * 1e4f), (int)MathF.Round(v.Y * 1e4f), (int)MathF.Round(v.Z * 1e4f));
            if (!weld.TryGetValue(key, out ids[i])) ids[i] = weld[key] = weld.Count;
        }
        var directed = new Dictionary<(int, int), int>();
        var indices = p.GetTriangleIndices();
        for (var t = 0; t < indices.Length; t += 3)
            for (var k = 0; k < 3; k++)
            {
                var edge = (ids[indices[t + k]], ids[indices[t + (k + 1) % 3]]);
                directed[edge] = directed.GetValueOrDefault(edge) + 1;
            }
        int open = 0, unpaired = 0;
        foreach (var ((a, b), count) in directed)
        {
            var back = directed.GetValueOrDefault((b, a));
            if (back == 0) open++;
            else if (back != count || count != 1) unpaired++;
        }
        return (open, unpaired, weld.Count);
    }

    /// <summary>Signed volume of the closed surface (positive when its triangles turn counter-clockwise seen from outside).</summary>
    internal static float Volume(MeshPrimitive p)
    {
        var indices = p.GetTriangleIndices();
        double volume = 0;
        for (var t = 0; t < indices.Length; t += 3)
            volume += Vector3.Dot(p.Positions[indices[t]], Vector3.Cross(p.Positions[indices[t + 1]], p.Positions[indices[t + 2]])) / 6.0;
        return (float)volume;
    }

    /// <summary>Asserts unit normals, unit tangents perpendicular to them with a ±1 sign, and normals on the side each triangle faces.</summary>
    internal static void AssertShading(MeshPrimitive p, string shape)
    {
        Assert.Equal(p.VertexCount, p.Normals!.Length);
        Assert.Equal(p.VertexCount, p.Tangents!.Length);
        Assert.Equal(p.VertexCount, p.TexCoords[0].Length);
        for (var i = 0; i < p.VertexCount; i++)
        {
            var (n, t) = (p.Normals[i], p.Tangents[i]);
            Assert.True(MathF.Abs(n.Length() - 1) < 1e-4f, $"{shape}: normal {i} has length {n.Length()}");
            Assert.True(MathF.Abs(new Vector3(t.X, t.Y, t.Z).Length() - 1) < 1e-4f, $"{shape}: tangent {i}");
            Assert.True(MathF.Abs(Vector3.Dot(n, new Vector3(t.X, t.Y, t.Z))) < 1e-3f, $"{shape}: tangent {i} is not perpendicular to its normal");
            Assert.True(t.W is 1 or -1, $"{shape}: tangent sign {t.W}");
        }
        var indices = p.GetTriangleIndices();
        for (var k = 0; k < indices.Length; k += 3)
        {
            var (a, b, c) = (indices[k], indices[k + 1], indices[k + 2]);
            var face = Vector3.Cross(p.Positions[b] - p.Positions[a], p.Positions[c] - p.Positions[a]);
            Assert.True(face.LengthSquared() > 1e-14f, $"{shape}: triangle {k / 3} is degenerate");
            foreach (var v in new[] { a, b, c })
                Assert.True(Vector3.Dot(face, p.Normals[v]) > 0, $"{shape}: vertex {v} of triangle {k / 3} has a normal on the other side");
        }
    }
}
