namespace Sufficit.Graphics.Tests;

/// <summary>
/// Order-independent comparison of two triangle primitives: every vertex of the candidate must have a reference vertex
/// at the same position (within a tolerance) with matching normal, texture coordinates, joints and weights, and every
/// triangle must exist in the reference with the same winding.
/// </summary>
internal sealed class GeometryMatch
{
    public float MaxPositionError { get; private set; }
    public float MinNormalDot { get; private set; } = 1;
    public float MaxTexCoordError { get; private set; }
    public float MaxWeightError { get; private set; }
    public int JointMismatches { get; private set; }
    /// <summary>Vertices whose normal deviates by more than about 8 degrees from the matched reference vertex.</summary>
    public int NormalOutliers { get; private set; }
    /// <summary>Vertices whose texture coordinates differ by more than the texture coordinate tolerance.</summary>
    public int TexCoordOutliers { get; private set; }
    public int MissingTriangles { get; private set; }
    public int FlippedTriangles { get; private set; }

    public static GeometryMatch Compare(MeshPrimitive reference, MeshPrimitive candidate, float tolerance, float texCoordTolerance = .01f)
    {
        var result = new GeometryMatch();
        var grid = new Dictionary<(int, int, int), List<int>>();
        (int, int, int) Cell(Vector3 p) => ((int)MathF.Floor(p.X / tolerance), (int)MathF.Floor(p.Y / tolerance), (int)MathF.Floor(p.Z / tolerance));
        for (var i = 0; i < reference.Positions.Length; i++)
        {
            var cell = Cell(reference.Positions[i]);
            if (!grid.TryGetValue(cell, out var list)) grid[cell] = list = [];
            list.Add(i);
        }
        IEnumerable<int> Near(Vector3 p)
        {
            var (x, y, z) = Cell(p);
            for (var dx = -1; dx <= 1; dx++)
                for (var dy = -1; dy <= 1; dy++)
                    for (var dz = -1; dz <= 1; dz++)
                        if (grid.TryGetValue((x + dx, y + dy, z + dz), out var list))
                            foreach (var i in list) yield return i;
        }

        var match = new int[candidate.Positions.Length];
        for (var v = 0; v < candidate.Positions.Length; v++)
        {
            var p = candidate.Positions[v];
            var best = -1;
            var bestScore = float.MaxValue;
            foreach (var r in Near(p))
            {
                var score = Vector3.Distance(p, reference.Positions[r]) / tolerance;
                if (candidate.Normals is { } n && reference.Normals is { } rn) score += 1 - Vector3.Dot(n[v], rn[r]);
                if (candidate.TexCoords.Count > 0 && reference.TexCoords.Count > 0) score += Vector2.Distance(candidate.TexCoords[0][v], reference.TexCoords[0][r]) * 100;
                if (candidate.Weights is { } w && reference.Weights is { } rw) score += Vector4.Distance(w[v], rw[r]) * 10;
                if (score < bestScore) (best, bestScore) = (r, score);
            }
            if (best < 0)
            {
                result.MaxPositionError = float.PositiveInfinity;
                continue;
            }
            match[v] = best;
            result.MaxPositionError = MathF.Max(result.MaxPositionError, Vector3.Distance(p, reference.Positions[best]));
            if (candidate.Normals is { } normals && reference.Normals is { } refNormals)
            {
                var dot = Vector3.Dot(normals[v], refNormals[best]);
                result.MinNormalDot = MathF.Min(result.MinNormalDot, dot);
                if (dot < .99f) result.NormalOutliers++;
            }
            if (candidate.TexCoords.Count > 0 && reference.TexCoords.Count > 0)
            {
                var error = Vector2.Distance(candidate.TexCoords[0][v], reference.TexCoords[0][best]);
                result.MaxTexCoordError = MathF.Max(result.MaxTexCoordError, error);
                if (error > texCoordTolerance) result.TexCoordOutliers++;
            }
            if (candidate.Weights is { } weights && reference.Weights is { } refWeights)
                result.MaxWeightError = MathF.Max(result.MaxWeightError, Vector4.Distance(weights[v], refWeights[best]));
            if (candidate.Joints is { } joints && reference.Joints is { } refJoints)
            {
                // Joints only matter where the weight is not zero.
                var (j, rj, wv) = (joints[v], refJoints[best], candidate.Weights?[v] ?? Vector4.One);
                if (wv.X > .01f && j.J0 != rj.J0 || wv.Y > .01f && j.J1 != rj.J1 || wv.Z > .01f && j.J2 != rj.J2 || wv.W > .01f && j.J3 != rj.J3)
                    result.JointMismatches++;
            }
        }

        // Every candidate triangle must have a reference triangle with corners within the tolerance, in the same cyclic order.
        var referenceIndices = reference.Indices ?? Enumerable.Range(0, reference.Positions.Length).Select(i => (uint)i).ToArray();
        var centroids = new Dictionary<(int, int, int), List<int>>();
        for (var t = 0; t + 2 < referenceIndices.Length; t += 3)
        {
            var cell = Cell(Centroid(reference.Positions, referenceIndices, t));
            if (!centroids.TryGetValue(cell, out var list)) centroids[cell] = list = [];
            list.Add(t);
        }
        var candidateIndices = candidate.Indices ?? Enumerable.Range(0, candidate.Positions.Length).Select(i => (uint)i).ToArray();
        for (var t = 0; t + 2 < candidateIndices.Length; t += 3)
        {
            var (a, b, c) = (candidate.Positions[candidateIndices[t]], candidate.Positions[candidateIndices[t + 1]], candidate.Positions[candidateIndices[t + 2]]);
            var (x, y, z) = Cell(Centroid(candidate.Positions, candidateIndices, t));
            bool found = false, flipped = false;
            for (var dx = -1; dx <= 1 && !found; dx++)
                for (var dy = -1; dy <= 1 && !found; dy++)
                    for (var dz = -1; dz <= 1 && !found; dz++)
                    {
                        if (!centroids.TryGetValue((x + dx, y + dy, z + dz), out var list)) continue;
                        foreach (var r in list)
                        {
                            var (ra, rb, rc) = (reference.Positions[referenceIndices[r]], reference.Positions[referenceIndices[r + 1]], reference.Positions[referenceIndices[r + 2]]);
                            if (Same(a, b, c, ra, rb, rc, tolerance) || Same(a, b, c, rb, rc, ra, tolerance) || Same(a, b, c, rc, ra, rb, tolerance)) found = true;
                            else if (Same(a, c, b, ra, rb, rc, tolerance) || Same(a, c, b, rb, rc, ra, tolerance) || Same(a, c, b, rc, ra, rb, tolerance)) flipped = true;
                            if (found) break;
                        }
                    }
            if (found) continue;
            if (flipped) result.FlippedTriangles++;
            else result.MissingTriangles++;
        }
        return result;
    }

    private static Vector3 Centroid(Vector3[] positions, uint[] indices, int t) =>
        (positions[indices[t]] + positions[indices[t + 1]] + positions[indices[t + 2]]) / 3;

    private static bool Same(Vector3 a, Vector3 b, Vector3 c, Vector3 ra, Vector3 rb, Vector3 rc, float tolerance) =>
        Vector3.Distance(a, ra) <= tolerance && Vector3.Distance(b, rb) <= tolerance && Vector3.Distance(c, rc) <= tolerance;

    public override string ToString() =>
        $"pos {MaxPositionError:g3}, normal dot {MinNormalDot:0.000} ({NormalOutliers} below 0.99), uv {MaxTexCoordError:g3} ({TexCoordOutliers} outliers), weights {MaxWeightError:g3}, " +
        $"joint mismatches {JointMismatches}, missing {MissingTriangles}, flipped {FlippedTriangles}";
}
