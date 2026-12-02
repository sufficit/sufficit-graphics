using System.Numerics;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics.Tests;

/// <summary>C34: cylinders, cones, icospheres, tori and the centred capsule are closed, outward, smoothly shaded and mapped.</summary>
public class MeshShapeTests
{
    public static TheoryData<string> Closed => new() { "cylinder", "cylinder-base", "cone", "tapered", "icosphere0", "icosphere1", "icosphere3", "torus" };

    private static MeshPrimitive Make(string shape) => shape switch
    {
        "cylinder" => MeshBuilder.Cylinder(.5f, 2, 24),
        "cylinder-base" => MeshBuilder.Cylinder(.5f, 2, 24, pivot: MeshPivot.Base),
        "cone" => MeshBuilder.Cone(1, 2, 32),
        "tapered" => MeshBuilder.TaperedCylinder(1, .25f, 1.5f, 16),
        "icosphere0" => MeshBuilder.Icosphere(1, 0),
        "icosphere1" => MeshBuilder.Icosphere(1, 1),
        "icosphere3" => MeshBuilder.Icosphere(1, 3),
        "torus" => MeshBuilder.Torus(1, .25f, 32, 12),
        _ => throw new ArgumentOutOfRangeException(nameof(shape)),
    };

    [Theory]
    [MemberData(nameof(Closed))]
    public void ShapesAreClosedOutwardAndSmoothlyShaded(string shape)
    {
        var p = Make(shape);
        var (open, unpaired, _) = MeshChecks.Edges(p);
        Assert.Equal(0, open);
        Assert.Equal(0, unpaired);
        Assert.True(MeshChecks.Volume(p) > 0, $"{shape} winds inwards");
        MeshChecks.AssertShading(p, shape);
    }

    [Fact]
    public void VolumesMatchTheShapes()
    {
        // Polygonal approximations: within a few percent of the smooth solid.
        Assert.Equal(MathF.PI * .25f * 2, MeshChecks.Volume(MeshBuilder.Cylinder(.5f, 2, 96)), .02f);
        Assert.Equal(MathF.PI * 2 / 3, MeshChecks.Volume(MeshBuilder.Cone(1, 2, 96)), .02f);
        Assert.Equal(4 * MathF.PI / 3, MeshChecks.Volume(MeshBuilder.Icosphere(1, 4)), .02f);
        Assert.Equal(2 * MathF.PI * MathF.PI * 1 * .25f * .25f, MeshChecks.Volume(MeshBuilder.Torus(1, .25f, 96, 48)), .01f);
        var h = 1.5f;
        Assert.Equal(MathF.PI * h / 3 * (1 + .25f + .0625f), MeshChecks.Volume(MeshBuilder.TaperedCylinder(1, .25f, h, 128)), .02f);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    public void IcospheresHaveTheGeodesicCounts(int subdivisions)
    {
        var p = MeshBuilder.Icosphere(2, subdivisions);
        var power = (int)Math.Pow(4, subdivisions);
        Assert.Equal(20 * power, p.GetTriangleIndices().Length / 3);
        Assert.Equal(10 * power + 2, MeshChecks.Edges(p).Distinct);
        foreach (var v in p.Positions) Assert.Equal(2, v.Length(), 1e-4f);
        // Nearly equal triangles: the largest is at most twice the smallest (a UV sphere's differ by orders of magnitude).
        var indices = p.GetTriangleIndices();
        var areas = Enumerable.Range(0, indices.Length / 3).Select(t =>
            Vector3.Cross(p.Positions[indices[t * 3 + 1]] - p.Positions[indices[t * 3]], p.Positions[indices[t * 3 + 2]] - p.Positions[indices[t * 3]]).Length()).ToList();
        Assert.InRange(areas.Max() / areas.Min(), 1, 2.1);
    }

    [Fact]
    public void IcosphereUvsFollowTheUvSphereWithoutWrappingTriangles()
    {
        var p = MeshBuilder.Icosphere(1, 3);
        var uv = p.TexCoords[0];
        for (var i = 0; i < p.VertexCount; i++)
        {
            var n = p.Normals![i];
            Assert.InRange(uv[i].Y, 0, 1);
            Assert.Equal(MathF.Acos(n.Y) / MathF.PI, uv[i].Y, 1e-4f);
            Assert.InRange(uv[i].X, 0, 1.2f);
        }
        var sphere = MeshBuilder.Sphere(1, 64, 32);
        // The same direction gets the same UV as on the UV sphere (away from the seam and the poles).
        var probe = Vector3.Normalize(new Vector3(.3f, .4f, .5f));
        var nearest = Enumerable.Range(0, sphere.VertexCount).MinBy(i => Vector3.Distance(sphere.Normals![i], probe));
        var mine = Enumerable.Range(0, p.VertexCount).MinBy(i => Vector3.Distance(p.Normals![i], probe));
        Assert.Equal(sphere.TexCoords[0][nearest].X, uv[mine].X, .03f);
        Assert.Equal(sphere.TexCoords[0][nearest].Y, uv[mine].Y, .03f);
        var indices = p.GetTriangleIndices();
        for (var t = 0; t < indices.Length; t += 3)
        {
            var us = new[] { uv[(int)indices[t]].X, uv[(int)indices[t + 1]].X, uv[(int)indices[t + 2]].X };
            Assert.True(us.Max() - us.Min() < .3f, $"triangle {t / 3} wraps around the seam");
        }
    }

    [Fact]
    public void CylinderLayoutCountsPivotAndUvs()
    {
        var p = MeshBuilder.Cylinder(.5f, 2, 24);
        // Sides: 2 rows of 25 columns; caps: a centre and 24 ring vertices each.
        Assert.Equal(2 * 25 + 2 * 25, p.VertexCount);
        Assert.Equal(2 * 24 + 2 * 24, p.GetTriangleIndices().Length / 3);
        Assert.True(Vector3.Distance(new Vector3(-.5f, -1, -.5f), p.Bounds.Min) < 1e-5f, $"{p.Bounds.Min}");
        Assert.True(Vector3.Distance(new Vector3(.5f, 1, .5f), p.Bounds.Max) < 1e-5f, $"{p.Bounds.Max}");
        var standing = MeshBuilder.Cylinder(.5f, 2, 24, pivot: MeshPivot.Base);
        Assert.Equal(0, standing.Bounds.Min.Y, 1e-6f);
        Assert.Equal(2, standing.Bounds.Max.Y, 1e-6f);
        foreach (var uv in p.TexCoords[0]) { Assert.InRange(uv.X, 0, 1); Assert.InRange(uv.Y, 0, 1); }
        // Side normals are horizontal; the cone's lean up by its slope.
        Assert.Equal(0, p.Normals![0].Y, 1e-6f);
        var cone = MeshBuilder.Cone(1, 2, 32);
        Assert.Equal(1 / MathF.Sqrt(5), cone.Normals![0].Y, 1e-5f);
        // A cone has one triangle per side segment and a base: 32 + 32.
        Assert.Equal(64, cone.GetTriangleIndices().Length / 3);
        Assert.Equal(2 * 33 + 33, cone.VertexCount);
        var open = MeshBuilder.Cylinder(.5f, 2, 24, caps: false);
        Assert.Equal(48, MeshChecks.Edges(open).Open);
    }

    [Fact]
    public void TorusLayoutAndRadii()
    {
        var p = MeshBuilder.Torus(1, .25f, 32, 12);
        Assert.Equal(33 * 13, p.VertexCount);
        Assert.Equal(32 * 12 * 2, p.GetTriangleIndices().Length / 3);
        for (var i = 0; i < p.VertexCount; i++)
        {
            var v = p.Positions[i];
            var ring = Vector3.Normalize(new Vector3(v.X, 0, v.Z));
            Assert.Equal(.25f, Vector3.Distance(v, ring), 1e-4f);
            Assert.InRange(p.TexCoords[0][i].X, 0, 1);
            Assert.InRange(p.TexCoords[0][i].Y, 0, 1);
        }
    }

    [Fact]
    public void CapsuleCanBeCentred()
    {
        var based = MeshBuilder.Capsule(.25f, 2);
        var centred = MeshBuilder.Capsule(.25f, 2, MeshPivot.Center);
        Assert.Equal(0, based.Bounds.Min.Y, 1e-5f);
        Assert.Equal(-1, centred.Bounds.Min.Y, 1e-5f);
        Assert.Equal(1, centred.Bounds.Max.Y, 1e-5f);
        Assert.Equal(based.VertexCount, centred.VertexCount);
        Assert.NotNull(centred.Tangents);
        Assert.Equal(based.TexCoords[0], centred.TexCoords[0]);
    }
}
