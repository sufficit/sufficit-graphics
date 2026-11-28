namespace Sufficit.Graphics.Tests;

public class MeshBuilderTests
{
    public static TheoryData<string> Shapes => new() { "box", "sphere", "plane", "capsule" };

    [Theory]
    [MemberData(nameof(Shapes))]
    public void TrianglesFaceOutwards(string shape)
    {
        var p = shape switch
        {
            "box" => Geometry.MeshBuilder.Box(new(1, 2, 3)),
            "sphere" => Geometry.MeshBuilder.Sphere(1),
            "plane" => Geometry.MeshBuilder.Plane(2, 2),
            _ => Geometry.MeshBuilder.Capsule(.2f, 1)
        };
        var center = shape == "capsule" ? new Vector3(0, .5f, 0) : shape == "plane" ? new Vector3(0, -1, 0) : Vector3.Zero;
        var indices = p.GetTriangleIndices();
        Assert.NotEmpty(indices);
        for (var i = 0; i < indices.Length; i += 3)
        {
            var (a, b, c) = (p.Positions[indices[i]], p.Positions[indices[i + 1]], p.Positions[indices[i + 2]]);
            var face = Vector3.Cross(b - a, c - a);
            if (face.LengthSquared() < 1e-12f) continue;
            Assert.True(Vector3.Dot(face, (a + b + c) / 3 - center) > 0, $"{shape} triangle {i / 3} faces inwards");
        }
        Assert.Equal(p.VertexCount, p.Normals!.Length);
    }
}
