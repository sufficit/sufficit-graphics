using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

public class WebGpuCascadeTests
{
    private static Scene Field()
    {
        var scene = new Scene();
        scene.Add(new Node("ground") { Mesh = MeshBuilder.ToMesh("g", MeshBuilder.Plane(400, 400)) });
        var leaf = new Material { AlphaMode = AlphaMode.Mask };
        for (var i = 0; i < 20; i++)
            scene.Add(new Node($"post{i}") { Translation = new(0, 1, -i * 10), Mesh = MeshBuilder.ToMesh("p", MeshBuilder.Box(new(1, 2, 1), i % 2 == 0 ? null : leaf)) });
        return scene;
    }

    [Fact]
    public void CascadesSplitTheShadowDistanceAndKeepNearCastersSharp()
    {
        var scene = Field();
        var camera = new OrbitCamera { Target = new(0, 1, -20), Radius = 10, Alpha = MathF.PI / 2, Beta = 1.3f, Near = .1f, Far = 1000 };
        var lighting = new SceneLighting { ShadowCascades = 3, ShadowDistance = 60 };
        var p = new PacketReader(new FrameBuilder(scene, new GpuResources(scene)).Build(camera, 1.5f, lighting));
        var g = FrameBuilder.HeaderWords;
        Assert.Equal(3, p.Header(21));
        Assert.Equal(3, p.Words[g + 49]);                              // cascade count in the shadow params
        var splits = Enumerable.Range(0, 3).Select(i => p.Words[g + 328 + i * 4]).ToArray();
        Assert.True(splits[0] < splits[1] && splits[1] < splits[2]);
        Assert.Equal(60, splits[2], 2);
        // Near cascades cover less ground, so their texels are finer.
        var offsets = Enumerable.Range(0, 3).Select(i => p.Words[g + 328 + i * 4 + 1]).ToArray();
        Assert.True(offsets[0] < offsets[1] && offsets[1] < offsets[2]);
    }

    [Fact]
    public void AlphaMaskedCastersKeepTheirMaterialInTheShadowPass()
    {
        var scene = Field();
        var camera = new OrbitCamera { Target = new(0, 1, -20), Radius = 10, Beta = 1.3f, Far = 1000 };
        var p = new PacketReader(new FrameBuilder(scene, new GpuResources(scene)).Build(camera, 1.5f, new SceneLighting { ShadowCascades = 1 }));
        // Shadow section: cascade counts, then draws of [pipeline (1 masked), mesh, material, first, count].
        var start = p.DrawsOffset + p.Header(1) * FrameBuilder.DrawWords + p.Header(21);
        var draws = Enumerable.Range(0, p.Header(5)).Select(d => (Pipeline: p.U(start + d * 5), Material: p.U(start + d * 5 + 2))).ToArray();
        Assert.Contains(draws, d => d.Pipeline == 1 && d.Material > 0);
        Assert.Contains(draws, d => d.Pipeline == 0);
    }
}
