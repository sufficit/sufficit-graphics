using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Formats.Gltf;
using Sufficit.Graphics.Formats.Obj;

namespace Sufficit.Graphics.Tests;

public class ObjTests
{
    private const string Mtl = """
        newmtl red
        Kd 1 0 0
        Ns 98
        d 0.5
        Pm 0.2
        newmtl blue tile
        Kd 0 0 1
        """;

    private const string Cube = """
        # quad + triangle, negative indices, vertex colours
        mtllib parts.mtl
        o Panel
        v 0 0 0 1 0 0
        v 1 0 0 0 1 0
        v 1 1 0 0 0 1
        v 0 1 0 1 1 1
        vt 0 0
        vt 1 0
        vt 1 1
        vt 0 1
        vn 0 0 1
        usemtl red
        f 1/1/1 2/2/1 3/3/1 4/4/1
        o Tip
        usemtl blue tile
        f -4//1 -3//1 -1//1
        """;

    private static Scene Read() => ObjReader.Read(new StringReader(Cube), new ObjReadOptions
    {
        ResolveFile = f => f == "parts.mtl" ? System.Text.Encoding.UTF8.GetBytes(Mtl) : null
    });

    [Fact]
    public void ReadsObjectsMaterialsAndFaces()
    {
        var scene = Read();
        Assert.Equal(["Panel", "Tip"], scene.Nodes.Select(n => n.Name));
        var panel = scene.Nodes[0].Mesh!.Primitives.Single();
        Assert.Equal(4, panel.VertexCount);
        Assert.Equal([0u, 1, 2, 0, 2, 3], panel.Indices);
        Assert.Equal(new Vector2(1, 0), panel.TexCoords[0][2]); // V flipped
        Assert.Equal(new Vector4(0, 1, 0, 1), panel.Colors![1]);
        var red = panel.Material!;
        Assert.Equal("red", red.Name);
        Assert.Equal(new Vector4(1, 0, 0, .5f), red.BaseColorFactor);
        Assert.Equal(AlphaMode.Blend, red.AlphaMode);
        Assert.Equal(.2f, red.MetallicFactor);
        Assert.InRange(red.RoughnessFactor, .13f, .15f);

        var tip = scene.Nodes[1].Mesh!.Primitives.Single();
        Assert.Equal("blue tile", tip.Material!.Name);
        Assert.Equal(new Vector3(0, 1, 0), tip.Positions[2]);
        Assert.Equal(3, scene.CountTriangles());
    }

    [Fact]
    public void ObjConvertsToGlb()
    {
        var round = GltfReader.Read(GltfWriter.ToGlb(Read()));
        Assert.Equal(3, round.CountTriangles());
        Assert.Equal(2, round.Materials.Count);
    }

    [Fact]
    public void ReportsTheLineOfInvalidStatements()
    {
        var e = Assert.Throws<FormatException>(() => ObjReader.Read(new StringReader("v 0 0 0\nf 1 2 3\n")));
        Assert.Contains("line 2", e.Message);
    }
}
