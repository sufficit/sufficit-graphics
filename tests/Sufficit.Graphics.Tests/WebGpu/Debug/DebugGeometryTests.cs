using System.Runtime.InteropServices;
using Sufficit.Graphics.Effects;
using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

// C18 T13: the wireframe view uploads one vertex per triangle corner (the shader's barycentric corner is its index % 3),
// the overdraw view recreates the pipelines; both are a C# decision on the resources.
public class DebugGeometryTests
{
    [Theory]
    [InlineData(DebugView.None, 0)]
    [InlineData(DebugView.BaseColor, 0)]
    [InlineData(DebugView.Wireframe, 1)]
    [InlineData(DebugView.Overdraw, 2)]
    public void OnlyTwoViewsNeedTheirOwnResources(DebugView view, int geometry) =>
        Assert.Equal((DebugGeometry)geometry, WebGpuRenderer.DebugGeometryOf(view));

    [Fact]
    public void ExpandedTrianglesGiveEveryCornerItsOwnVertex()
    {
        var quad = new MeshPrimitive
        {
            Positions = [new(0, 0, 0), new(1, 0, 0), new(1, 1, 0), new(0, 1, 0)],
            Indices = [0, 1, 2, 0, 2, 3]
        };
        var s = VertexStreams.Build(quad, expand: true);
        Assert.Equal(6, s.IndexCount);
        Assert.Equal([0u, 1, 2, 3, 4, 5], MemoryMarshal.Cast<byte, uint>(s.Indices).ToArray());
        var positions = MemoryMarshal.Cast<byte, Vector3>(s.Positions).ToArray();
        Assert.Equal([quad.Positions[0], quad.Positions[1], quad.Positions[2], quad.Positions[0], quad.Positions[2], quad.Positions[3]], positions);
        Assert.Equal(6 * 16, s.Uvs.Length);
        // The indexed upload is unchanged.
        Assert.Equal(4 * 12, VertexStreams.Build(quad).Positions.Length);
    }

    [Fact]
    public void LinesAreNotExpanded()
    {
        var line = new MeshPrimitive { Positions = [Vector3.Zero, Vector3.UnitX, Vector3.UnitY], Topology = PrimitiveTopology.LineStrip };
        Assert.Equal(VertexStreams.Build(line).Positions, VertexStreams.Build(line, expand: true).Positions);
    }

    [Fact]
    public void WireframeResourcesExpandMorphDeltasButNotWater()
    {
        var mesh = MeshBuilder.Box(Vector3.One);
        mesh.Targets.Add(new MorphTarget { Positions = Enumerable.Repeat(new Vector3(0, .1f, 0), mesh.VertexCount).ToArray() });
        var scene = new Scene();
        scene.Add(new Node("box") { Mesh = MeshBuilder.ToMesh("box", mesh) });
        var water = new WaterSurface { Size = new(4, 4), Resolution = 8 };
        var normal = new GpuResources(scene, [water]);
        var wire = new GpuResources(scene, [water], DebugGeometry.Wireframe);
        var corners = mesh.Indices!.Length;
        Assert.Equal((mesh.VertexCount, corners), (normal.MorphVertices(mesh), wire.MorphVertices(mesh)));
        Assert.Equal(normal.MorphDeltas.Count / mesh.VertexCount * corners, wire.MorphDeltas.Count);
        Assert.Equal(corners, wire.Streams(wire.MeshId(mesh)).IndexCount);
        var grid = wire.WaterMeshes[water];
        Assert.Equal(normal.Streams(grid).Positions, wire.Streams(grid).Positions);
    }
}
