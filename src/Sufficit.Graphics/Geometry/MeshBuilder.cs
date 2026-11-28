using System.Numerics;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.Geometry;

/// <summary>Procedural primitives with normals, UVs and counter-clockwise (outward-facing) triangles.</summary>
public static class MeshBuilder
{
    /// <summary>Axis-aligned box centred on the origin.</summary>
    public static MeshPrimitive Box(Vector3 size, Material? material = null)
    {
        var h = size / 2;
        var positions = new List<Vector3>();
        var normals = new List<Vector3>();
        var uvs = new List<Vector2>();
        var indices = new List<uint>();
        void Face(Vector3 normal, Vector3 u, Vector3 v)
        {
            var start = (uint)positions.Count;
            var center = normal * h;
            Vector3[] corners = [center - u - v, center + u - v, center + u + v, center - u + v];
            Vector2[] uv = [new(0, 1), new(1, 1), new(1, 0), new(0, 0)];
            for (var i = 0; i < 4; i++) { positions.Add(corners[i]); normals.Add(normal); uvs.Add(uv[i]); }
            indices.AddRange([start, start + 1, start + 2, start, start + 2, start + 3]);
        }
        Face(Vector3.UnitX, new(0, 0, -h.Z), new(0, h.Y, 0));
        Face(-Vector3.UnitX, new(0, 0, h.Z), new(0, h.Y, 0));
        Face(Vector3.UnitY, new(h.X, 0, 0), new(0, 0, -h.Z));
        Face(-Vector3.UnitY, new(h.X, 0, 0), new(0, 0, h.Z));
        Face(Vector3.UnitZ, new(h.X, 0, 0), new(0, h.Y, 0));
        Face(-Vector3.UnitZ, new(-h.X, 0, 0), new(0, h.Y, 0));
        var primitive = new MeshPrimitive { Positions = [.. positions], Normals = [.. normals], Indices = [.. indices], Material = material };
        primitive.TexCoords.Add([.. uvs]);
        return primitive;
    }

    /// <summary>UV sphere centred on the origin.</summary>
    public static MeshPrimitive Sphere(float radius, int segments = 32, int rings = 16, Material? material = null)
    {
        segments = Math.Max(3, segments);
        rings = Math.Max(2, rings);
        var positions = new List<Vector3>();
        var normals = new List<Vector3>();
        var uvs = new List<Vector2>();
        for (var r = 0; r <= rings; r++)
        {
            var phi = MathF.PI * r / rings;
            for (var s = 0; s <= segments; s++)
            {
                var theta = 2 * MathF.PI * s / segments;
                var n = new Vector3(MathF.Sin(phi) * MathF.Sin(theta), MathF.Cos(phi), MathF.Sin(phi) * MathF.Cos(theta));
                positions.Add(n * radius);
                normals.Add(n);
                uvs.Add(new Vector2((float)s / segments, (float)r / rings));
            }
        }
        var indices = new List<uint>();
        var stride = segments + 1;
        for (var r = 0; r < rings; r++)
            for (var s = 0; s < segments; s++)
            {
                var a = (uint)(r * stride + s);
                var b = a + (uint)stride;
                if (r > 0) indices.AddRange([a, b, a + 1]);
                if (r < rings - 1) indices.AddRange([a + 1, b, b + 1]);
            }
        var primitive = new MeshPrimitive { Positions = [.. positions], Normals = [.. normals], Indices = [.. indices], Material = material };
        primitive.TexCoords.Add([.. uvs]);
        return primitive;
    }

    /// <summary>Horizontal plane on XZ facing +Y.</summary>
    public static MeshPrimitive Plane(float width, float depth, Material? material = null)
    {
        var (x, z) = (width / 2, depth / 2);
        var primitive = new MeshPrimitive
        {
            Positions = [new(-x, 0, z), new(x, 0, z), new(x, 0, -z), new(-x, 0, -z)],
            Normals = [Vector3.UnitY, Vector3.UnitY, Vector3.UnitY, Vector3.UnitY],
            Indices = [0, 1, 2, 0, 2, 3],
            Material = material
        };
        primitive.TexCoords.Add([new(0, 1), new(1, 1), new(1, 0), new(0, 0)]);
        return primitive;
    }

    /// <summary>Capsule along +Y from 0 to <paramref name="height"/> (pivot at the base), handy for limbs.</summary>
    public static MeshPrimitive Capsule(float radius, float height, int segments = 24, int capRings = 6, Material? material = null)
    {
        var cylinder = Math.Max(0, height - 2 * radius);
        var positions = new List<Vector3>();
        var normals = new List<Vector3>();
        var uvs = new List<Vector2>();
        var rows = new List<(float Y, float Ring, Vector3 NormalY)>();
        for (var i = 0; i <= capRings; i++)
        {
            var a = -MathF.PI / 2 + MathF.PI / 2 * i / capRings;
            rows.Add((radius + MathF.Sin(a) * radius, MathF.Cos(a), new Vector3(0, MathF.Sin(a), 0)));
        }
        for (var i = 0; i <= capRings; i++)
        {
            var a = MathF.PI / 2 * i / capRings;
            rows.Add((radius + cylinder + MathF.Sin(a) * radius, MathF.Cos(a), new Vector3(0, MathF.Sin(a), 0)));
        }
        foreach (var (y, ring, ny) in rows)
            for (var s = 0; s <= segments; s++)
            {
                var theta = 2 * MathF.PI * s / segments;
                var around = new Vector3(MathF.Sin(theta), 0, MathF.Cos(theta));
                positions.Add(around * ring * radius + new Vector3(0, y, 0));
                normals.Add(Vector3.Normalize(around * ring + ny + new Vector3(0, 1e-6f, 0)));
                uvs.Add(new Vector2((float)s / segments, 1 - y / Math.Max(1e-6f, height)));
            }
        var indices = new List<uint>();
        var stride = segments + 1;
        for (var r = 0; r < rows.Count - 1; r++)
            for (var s = 0; s < segments; s++)
            {
                var a = (uint)(r * stride + s);
                var b = a + (uint)stride;
                indices.AddRange([a, a + 1, b, a + 1, b + 1, b]);
            }
        var primitive = new MeshPrimitive { Positions = [.. positions], Normals = [.. normals], Indices = [.. indices], Material = material };
        primitive.TexCoords.Add([.. uvs]);
        return primitive;
    }

    /// <summary>Wraps primitives into a mesh.</summary>
    public static Mesh ToMesh(string? name, params MeshPrimitive[] primitives)
    {
        var mesh = new Mesh { Name = name };
        mesh.Primitives.AddRange(primitives);
        return mesh;
    }
}
