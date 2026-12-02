using System.Numerics;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.Geometry;

public static partial class MeshBuilder
{
    /// <summary>Cylinder along +Y with flat caps, smooth sides, a UV seam at +Z and tangents.</summary>
    /// <param name="radius">Radius.</param>
    /// <param name="height">Height.</param>
    /// <param name="segments">Segments around the axis (at least 3).</param>
    /// <param name="caps">Close the ends with discs.</param>
    /// <param name="pivot">Origin at the middle (default) or at the base.</param>
    /// <param name="material">Material.</param>
    public static MeshPrimitive Cylinder(float radius, float height, int segments = 32, bool caps = true, MeshPivot pivot = MeshPivot.Center,
        Material? material = null) => TaperedCylinder(radius, radius, height, segments, caps, pivot, material);

    /// <summary>Cone along +Y with its apex at the top and a flat base disc.</summary>
    /// <param name="radius">Radius of the base.</param>
    /// <param name="height">Height from the base to the apex.</param>
    /// <param name="segments">Segments around the axis (at least 3).</param>
    /// <param name="cap">Close the base with a disc.</param>
    /// <param name="pivot">Origin at the middle (default) or at the base.</param>
    /// <param name="material">Material.</param>
    public static MeshPrimitive Cone(float radius, float height, int segments = 32, bool cap = true, MeshPivot pivot = MeshPivot.Center,
        Material? material = null) => TaperedCylinder(radius, 0, height, segments, cap, pivot, material);

    /// <summary>
    /// A cylinder whose radius changes linearly from <paramref name="bottomRadius"/> to <paramref name="topRadius"/> (either
    /// may be 0 for a cone), along +Y. Sides: <paramref name="segments"/> + 1 columns (the seam is duplicated) of two rows,
    /// normals perpendicular to the slanted side, U around from +Z towards +X, V 0 at the top and 1 at the bottom. Caps: a
    /// centre and a ring each, planar UVs. Counter-clockwise outward triangles, unit normals and tangents.
    /// </summary>
    /// <param name="bottomRadius">Radius at the bottom.</param>
    /// <param name="topRadius">Radius at the top.</param>
    /// <param name="height">Height.</param>
    /// <param name="segments">Segments around the axis (at least 3).</param>
    /// <param name="caps">Close the ends that have a radius with discs.</param>
    /// <param name="pivot">Origin at the middle (default) or at the base.</param>
    /// <param name="material">Material.</param>
    public static MeshPrimitive TaperedCylinder(float bottomRadius, float topRadius, float height, int segments = 32, bool caps = true,
        MeshPivot pivot = MeshPivot.Center, Material? material = null)
    {
        segments = Math.Clamp(segments, 3, 4096);
        (bottomRadius, topRadius) = (Math.Max(0, bottomRadius), Math.Max(0, topRadius));
        var bottom = pivot == MeshPivot.Base ? 0 : -height / 2;
        var top = bottom + height;
        var slope = height > 0 ? (bottomRadius - topRadius) / height : 0;
        var positions = new List<Vector3>();
        var normals = new List<Vector3>();
        var uvs = new List<Vector2>();
        var indices = new List<uint>();
        // Exactly the same corner positions for the side and the caps, so the shape is closed.
        Vector3 Ring(int s, float radius, float y) => Around(s, segments) * radius + new Vector3(0, y, 0);
        for (var row = 0; row < 2; row++)
            for (var s = 0; s <= segments; s++)
            {
                var around = Around(s, segments);
                positions.Add(Ring(s, row == 0 ? bottomRadius : topRadius, row == 0 ? bottom : top));
                normals.Add(Vector3.Normalize(around + new Vector3(0, slope, 0)));
                uvs.Add(new Vector2((float)s / segments, row == 0 ? 1 : 0));
            }
        var stride = (uint)(segments + 1);
        for (uint s = 0; s < segments; s++)
        {
            var (a, b) = (s, s + stride);
            // A side ring of radius 0 is a point: one triangle per segment there, none degenerate.
            if (bottomRadius > 0) indices.AddRange([a, a + 1, b]);
            if (topRadius > 0) indices.AddRange([a + 1, b + 1, b]);
        }
        if (caps && bottomRadius > 0) Cap(bottom, bottomRadius, -1);
        if (caps && topRadius > 0) Cap(top, topRadius, 1);

        void Cap(float y, float radius, int facing)
        {
            var centre = (uint)positions.Count;
            var normal = new Vector3(0, facing, 0);
            positions.Add(new Vector3(0, y, 0));
            normals.Add(normal);
            uvs.Add(new Vector2(.5f, .5f));
            for (var s = 0; s < segments; s++)
            {
                var around = Around(s, segments);
                positions.Add(Ring(s, radius, y));
                normals.Add(normal);
                // Seen from outside: +X to the right, and +Z down the image on the top disc, up it on the bottom one.
                uvs.Add(new Vector2(.5f + around.X * .5f, .5f + around.Z * .5f * facing));
            }
            for (uint s = 0; s < segments; s++)
            {
                var (p, q) = (centre + 1 + s, centre + 1 + (s + 1) % (uint)segments);
                if (facing > 0) indices.AddRange([centre, p, q]);
                else indices.AddRange([centre, q, p]);
            }
        }
        return Finish(positions, normals, uvs, indices, material);
    }

    /// <summary>Capsule along +Y with its origin at the base (as <see cref="Capsule(float, float, int, int, Material?)"/>) or at the middle.</summary>
    /// <param name="radius">Radius of the body and the hemispheres.</param>
    /// <param name="height">Total height, hemispheres included.</param>
    /// <param name="pivot">Origin at the base or at the middle.</param>
    /// <param name="segments">Segments around the axis.</param>
    /// <param name="capRings">Rings per hemisphere.</param>
    /// <param name="material">Material.</param>
    public static MeshPrimitive Capsule(float radius, float height, MeshPivot pivot, int segments = 24, int capRings = 6, Material? material = null)
    {
        var capsule = Capsule(radius, height, segments, capRings, material);
        if (pivot == MeshPivot.Center)
            for (var i = 0; i < capsule.Positions.Length; i++) capsule.Positions[i].Y -= Math.Max(height, 2 * radius) / 2;
        capsule.ComputeTangents();
        return capsule;
    }

    // Unit direction of column s: +Z at s = 0, turning towards +X.
    private static Vector3 Around(int s, int segments)
    {
        var theta = 2 * MathF.PI * (s % segments) / segments;
        return new Vector3(MathF.Sin(theta), 0, MathF.Cos(theta));
    }

    private static MeshPrimitive Finish(List<Vector3> positions, List<Vector3> normals, List<Vector2> uvs, List<uint> indices, Material? material)
    {
        var primitive = new MeshPrimitive { Positions = [.. positions], Normals = [.. normals], Indices = [.. indices], Material = material };
        primitive.TexCoords.Add([.. uvs]);
        primitive.ComputeTangents();
        return primitive;
    }
}
