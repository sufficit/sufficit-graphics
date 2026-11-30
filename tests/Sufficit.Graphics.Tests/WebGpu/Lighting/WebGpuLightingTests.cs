using System.Runtime.InteropServices;
using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

public class WebGpuLightingTests
{
    private const int G = FrameBuilder.HeaderWords;

    private static float[] Frame(Scene scene, SceneLighting? lighting = null) =>
        MemoryMarshal.Cast<byte, float>(new FrameBuilder(scene, new GpuResources(scene)).Build(new OrbitCamera(), 1, lighting ?? new SceneLighting())).ToArray();

    private static Scene Box()
    {
        var scene = new Scene();
        scene.Add(new Node("box") { Mesh = MeshBuilder.ToMesh("b", MeshBuilder.Box(Vector3.One)) });
        return scene;
    }

    [Fact]
    public void WithoutSceneLightsUsesSunAndHemisphereWithShadow()
    {
        var w = Frame(Box());
        Assert.Equal(1, w[G + 30]);  // light count
        Assert.Equal(0, w[G + 31]);  // shadow light index
        Assert.Equal(1, w[G + 51]);  // shadows enabled
        Assert.Equal(.9f, w[G + 20], 4); // sky
        Assert.Equal(0, w[G + 52 + 3]); // directional kind
        Assert.Equal(2.2f, w[G + 52 + 8], 4);
    }

    [Fact]
    public void SceneLightsReplaceDefaultsAndEncodeKindRangeAndCone()
    {
        var scene = Box();
        scene.Add(new Node("lamp") { Translation = new(0, 3, 0), Light = new Light { Kind = LightKind.Spot, Intensity = 40, Range = 10, InnerConeAngle = .2f, OuterConeAngle = .5f } });
        var p = new PacketReader(new FrameBuilder(scene, new GpuResources(scene)).Build(new OrbitCamera(), 1, new SceneLighting()));
        var w = p.Words;
        Assert.Equal(0, w[G + 30]);  // no directional lights in the globals
        Assert.Equal(1, w[G + GlobalsLayout.ClusterParams + 3]); // one clustered local light
        Assert.Equal(1, p.Header(30));
        Assert.Equal(-1, w[G + 31]); // without directional lights there are no cascades
        Assert.Equal(0, w[G + 51]);
        Assert.Equal(1, w[G + GlobalsLayout.SpotShadowParams]); // the spot light has its own shadow map (its cone reaches the screen)
        Assert.Equal(1, w[p.LocalLight(0) + 14]);
        Assert.Equal(0, w[G + 20]);  // no hemisphere with scene lights
        var light = p.LocalLight(0);
        Assert.Equal(new Vector3(0, 3, 0), new Vector3(w[light], w[light + 1], w[light + 2]));
        Assert.Equal(2, w[light + 3]);
        Assert.Equal(10, w[light + 7]);
        Assert.Equal(40, w[light + 8], 3);
        Assert.Equal(MathF.Cos(.2f), w[light + 11], 4);
        Assert.Equal(MathF.Cos(.5f), w[light + 12], 4);
        // Light points down local -Z.
        Assert.Equal(-1, w[light + 6], 4);
    }

    [Fact]
    public void ShadowProjectionContainsTheScene()
    {
        var scene = Box();
        var builder = new FrameBuilder(scene, new GpuResources(scene));
        builder.Build(new OrbitCamera(), 1, new SceneLighting());
        var matrix = builder.ShadowMatrix(Vector3.Normalize(new Vector3(-.4f, -1, -.6f)), out var radius);
        Assert.True(radius > .8f);
        foreach (var corner in new[] { new Vector3(-.5f), new Vector3(.5f), new Vector3(-.5f, .5f, -.5f), new Vector3(.5f, -.5f, .5f) })
        {
            var clip = Vector4.Transform(new Vector4(corner, 1), matrix);
            Assert.InRange(clip.X / clip.W, -1, 1);
            Assert.InRange(clip.Y / clip.W, -1, 1);
            Assert.InRange(clip.Z / clip.W, 0, 1);
        }
    }

    [Fact]
    public void ShadowsCanBeDisabled()
    {
        var w = Frame(Box(), new SceneLighting { Shadows = false });
        Assert.Equal(0, w[G + 51]);
        Assert.Equal(0u, BitConverter.SingleToUInt32Bits(w[5]));
    }
}
