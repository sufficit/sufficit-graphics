using System.Numerics;

namespace Sufficit.Graphics;

public sealed partial class MeshPrimitive
{
    /// <summary>
    /// Computes per-vertex tangents from the triangles and the UV set <paramref name="texCoord"/>, as the glTF
    /// specification asks for when a normal-mapped primitive has no TANGENT attribute. Follows MikkTSpace's choices
    /// where they matter for shading: each triangle's tangent and bitangent are weighted by the corner angle, the
    /// tangent is orthogonalised against the vertex normal, and W is the bitangent sign (+1 or -1, glTF convention). Vertices that
    /// triangles of both handedness share keep the sign of the larger weight (MikkTSpace would split them).
    /// Does nothing without normals or that UV set.
    /// </summary>
    /// <returns>True when tangents were computed.</returns>
    public bool ComputeTangents(int texCoord = 0)
    {
        if (Normals is not { } normals || texCoord < 0 || texCoord >= TexCoords.Count) return false;
        var uv = TexCoords[texCoord];
        if (uv.Length != Positions.Length || normals.Length != Positions.Length) return false;
        var indices = GetTriangleIndices();
        var tangents = new Vector3[Positions.Length];
        var bitangents = new Vector3[Positions.Length];
        for (var i = 0; i + 2 < indices.Length; i += 3)
        {
            var (a, b, c) = (indices[i], indices[i + 1], indices[i + 2]);
            var (p0, p1, p2) = (Positions[a], Positions[b], Positions[c]);
            var (e1, e2) = (p1 - p0, p2 - p0);
            var (d1, d2) = (uv[b] - uv[a], uv[c] - uv[a]);
            var det = d1.X * d2.Y - d2.X * d1.Y;
            if (MathF.Abs(det) < 1e-20f || !float.IsFinite(det)) continue;
            var r = 1 / det;
            var t = (e1 * d2.Y - e2 * d1.Y) * r;
            var s = (e2 * d1.X - e1 * d2.X) * r;
            if (!float.IsFinite(t.LengthSquared()) || !float.IsFinite(s.LengthSquared())) continue;
            Accumulate(a, Angle(p1 - p0, p2 - p0));
            Accumulate(b, Angle(p2 - p1, p0 - p1));
            Accumulate(c, Angle(p0 - p2, p1 - p2));

            void Accumulate(uint vertex, float angle)
            {
                // MikkTSpace weights by angle the tangent projected onto the vertex normal's plane, normalised.
                var n = normals[vertex];
                var tp = t - n * Vector3.Dot(n, t);
                var sp = s - n * Vector3.Dot(n, s);
                if (tp.LengthSquared() > 1e-30f) tangents[vertex] += Vector3.Normalize(tp) * angle;
                if (sp.LengthSquared() > 1e-30f) bitangents[vertex] += Vector3.Normalize(sp) * angle;
            }
        }
        var result = new Vector4[Positions.Length];
        for (var v = 0; v < result.Length; v++)
        {
            var n = normals[v];
            var t = tangents[v] - n * Vector3.Dot(n, tangents[v]);
            if (t.LengthSquared() < 1e-20f)
            {
                // No usable UV gradient here: any direction perpendicular to the normal.
                t = Vector3.Cross(MathF.Abs(n.Y) < .99f ? Vector3.UnitY : Vector3.UnitX, n);
                if (t.LengthSquared() < 1e-20f) t = Vector3.UnitX;
            }
            t = Vector3.Normalize(t);
            // glTF: bitangent = cross(normal, tangent) * W points to decreasing V (V grows downwards in the image).
            var sign = Vector3.Dot(Vector3.Cross(n, t), bitangents[v]) > 0 ? -1f : 1f;
            result[v] = new Vector4(t, sign);
        }
        Tangents = result;
        return true;
    }

    private static float Angle(Vector3 u, Vector3 v)
    {
        var lengths = MathF.Sqrt(u.LengthSquared() * v.LengthSquared());
        return lengths > 0 ? MathF.Acos(Math.Clamp(Vector3.Dot(u, v) / lengths, -1f, 1f)) : 0;
    }
}
