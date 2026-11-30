using System.Numerics;
using Sufficit.Graphics;

namespace Sufficit.Graphics.Effects;

/// <summary>Builds leaf deformation shapes from the connected components of a triangle mesh.</summary>
public static partial class FoliageResponse
{
    /// <summary>Returns two local-space displacement arrays in vertex order. The leaf hinges remain fixed.</summary>
    public static (Vector3[] A, Vector3[] B) BuildShapes(MeshPrimitive primitive)
    {
        ArgumentNullException.ThrowIfNull(primitive);
        var vertices = primitive.Positions;
        if (vertices.Length == 0) return ([], []);
        var parents = Enumerable.Range(0, vertices.Length).ToArray();
        int Find(int vertex)
        {
            while (parents[vertex] != vertex)
            {
                parents[vertex] = parents[parents[vertex]];
                vertex = parents[vertex];
            }
            return vertex;
        }

        var positions = new Dictionary<Vector3, int>();
        for (var i = 0; i < vertices.Length; i++)
        {
            // Weld exact position duplicates at UV seams so folded cards flex without a visible tear.
            if (positions.TryGetValue(vertices[i], out var previous)) parents[Find(i)] = Find(previous);
            else positions.Add(vertices[i], i);
        }
        var indices = primitive.GetTriangleIndices();
        for (var i = 0; i < indices.Length; i += 3)
        {
            var root = Find((int)indices[i]);
            parents[Find((int)indices[i + 1])] = root;
            parents[Find((int)indices[i + 2])] = root;
        }

        var a = new Vector3[vertices.Length];
        var b = new Vector3[vertices.Length];
        var center = primitive.Bounds.Center;
        foreach (var island in Enumerable.Range(0, vertices.Length).GroupBy(Find))
        {
            // The inner edge of each leaf card stays attached. Flex grows towards its free edge.
            float RadiusSquared(Vector3 p) => (p.X - center.X) * (p.X - center.X) + (p.Z - center.Z) * (p.Z - center.Z);
            var hinge = vertices[island.MinBy(i => RadiusSquared(vertices[i]))];
            var length = island.Max(i => Vector3.Distance(vertices[i], hinge));
            if (length < 1e-5f) continue;
            var phase = island.Key * 2.399963f;
            var radial = new Vector3(hinge.X - center.X, 0, hinge.Z - center.Z);
            var sideways = radial.LengthSquared() > 1e-8f ? Vector3.Normalize(Vector3.Cross(Vector3.UnitY, radial)) : Vector3.UnitZ;
            foreach (var vertex in island)
            {
                var fraction = Vector3.Distance(vertices[vertex], hinge) / length;
                var flex = length * .22f * fraction * fraction;
                a[vertex] = flex * (Vector3.UnitY * MathF.Cos(phase) + sideways * (.45f * MathF.Sin(phase)));
                b[vertex] = flex * (Vector3.UnitY * MathF.Sin(phase) - sideways * (.45f * MathF.Cos(phase)));
            }
        }
        return (a, b);
    }
}
