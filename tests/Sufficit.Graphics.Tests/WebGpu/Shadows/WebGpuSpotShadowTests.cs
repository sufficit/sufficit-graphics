using System.Numerics;
using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

// C15k: every spot light within a budget casts its own shadow.
public class WebGpuSpotShadowTests
{
    private const int G = FrameBuilder.HeaderWords;

    // Street lamps over a ground with a crate under each; spot lights shine down (-Z turned to -Y).
    internal static Scene Lamps(params (Vector3 Position, float Intensity)[] lamps)
    {
        var scene = new Scene();
        scene.Add(new Node("ground") { Mesh = MeshBuilder.ToMesh("g", MeshBuilder.Plane(80, 80)) });
        foreach (var (position, intensity) in lamps)
        {
            scene.Add(new Node("crate") { Translation = new(position.X, .5f, position.Z), Mesh = MeshBuilder.ToMesh("c", MeshBuilder.Box(Vector3.One)) });
            scene.Add(new Node("lamp")
            {
                Translation = position,
                Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2),
                Light = new Light { Kind = LightKind.Spot, Intensity = intensity, Range = 12, InnerConeAngle = .3f, OuterConeAngle = .6f },
            });
        }
        return scene;
    }

    [Fact]
    public void EverySpotLightWithinTheBudgetCastsItsOwnShadow()
    {
        var scene = Lamps((new(-4, 5, 0), 100), (new(4, 5, 0), 100), (new(0, 5, -4), 100));
        var camera = new OrbitCamera { Radius = 14, Beta = 1.1f };
        var p = new PacketReader(new FrameBuilder(scene, new GpuResources(scene)).Build(camera, 1, new SceneLighting()));
        Assert.Equal(0, p.Header(21));                   // no directional light: no cascades
        Assert.Equal(3, p.Header(27));                   // one pass per spot light
        Assert.Equal(1024, p.Header(28));
        Assert.Equal(4, p.Header(29));                   // layer capacity is the default budget
        Assert.Equal(3, p.Words[G + GlobalsLayout.SpotShadowParams]);
        var slots = Enumerable.Range(0, 3).Select(i => (int)p.Words[p.LocalLight(i) + 14]).OrderBy(s => s).ToArray();
        Assert.Equal([1, 2, 3], slots);
        // Each spot pass looks down at its own crate and draws casters; its matrix is also in the globals.
        var counts = Enumerable.Range(0, p.ShadowPasses).Select(i => (int)p.U(p.ShadowCountsOffset + i)).ToArray();
        for (var s = 0; s < 3; s++)
        {
            Assert.True(counts[s] > 0);
            var light = p.LocalLight(s);
            var matrix = p.ShadowPassMatrix((int)p.Words[light + 14] - 1);
            var clip = Vector4.Transform(new Vector4(p.Words[light], .5f, p.Words[light + 2], 1), matrix);
            Assert.InRange(clip.X / clip.W, -.1f, .1f);
            Assert.InRange(clip.Z / clip.W, 0, 1);
            Assert.Equal(matrix.M11, p.Words[G + GlobalsLayout.SpotShadows + ((int)p.Words[light + 14] - 1) * 16], 5);
            Assert.True(p.Words[light + 15] > 0);        // texel width per metre for the normal offset
        }
    }

    [Fact]
    public void SpotShadowsAreBudgetedToTheStrongestLightsOnScreen()
    {
        var scene = Lamps((new(-4, 5, 0), 50), (new(4, 5, 0), 400), (new(0, 5, -4), 200), (new(0, 5, 400), 1000));
        var camera = new OrbitCamera { Radius = 14, Beta = 1.1f, Far = 1000 };
        var p = new PacketReader(new FrameBuilder(scene, new GpuResources(scene)).Build(camera, 1, new SceneLighting { SpotShadows = 2 }));
        Assert.Equal(2, p.Header(27));
        Assert.Equal(2, p.Header(29));
        var slots = Enumerable.Range(0, 4).Select(i => p.Words[p.LocalLight(i) + 14]).ToArray();
        Assert.Equal(0, slots[0]);                        // weakest
        Assert.Equal(1, slots[1]);                        // strongest on screen first
        Assert.Equal(2, slots[2]);
        Assert.Equal(0, slots[3]);                        // 400 m behind the camera
        var none = new PacketReader(new FrameBuilder(scene, new GpuResources(scene)).Build(camera, 1, new SceneLighting { SpotShadows = 0 }));
        Assert.Equal(0, none.Header(27));
        Assert.Equal(0, none.Header(29));                 // no budget: the spot array is not allocated
        Assert.Equal(0, none.Words[G + GlobalsLayout.SpotShadowParams]);
    }

    [Fact]
    public void SpotBoundsEncloseTheCone()
    {
        foreach (var angle in new[] { .2f, .6f, 1f, 1.5f })
        {
            var (center, radius) = SpotShadowPlanner.SpotBounds(Vector3.Zero, -Vector3.UnitY, 10, angle);
            Assert.True(Vector3.Distance(center, Vector3.Zero) <= radius + 1e-3f);
            Assert.True(Vector3.Distance(center, -Vector3.UnitY * 10) <= radius + 1e-3f);
            var rim = new Vector3(MathF.Sin(angle), -MathF.Cos(angle), 0) * 10;
            Assert.True(Vector3.Distance(center, rim) <= radius + 1e-3f);
        }
    }

    [Fact]
    public void LocalShadowsUseFloatDepthAndTexelScaledBiases()
    {
        Assert.Equal("depth32float", FrameBuilder.LocalShadowFormat);
        Assert.Equal("depth16unorm", FrameBuilder.CascadeShadowFormat);
        var scene = Lamps((new(0, 5, 0), 100));
        var lighting = new SceneLighting { PointShadowMapSize = 256, ShadowNormalBias = 2 };
        var p = new PacketReader(new FrameBuilder(scene, new GpuResources(scene)).Build(new OrbitCamera { Radius = 14, Beta = 1.1f }, 1, lighting));
        Assert.Equal(1f / 1024, p.Words[G + GlobalsLayout.SpotShadowParams + 2], 6);
        Assert.Equal(2 * (1 + 6f / 256) / 256, p.Words[G + GlobalsLayout.PointShadowParams + 3], 6);   // point texel width per metre
        Assert.Equal(FrameBuilder.LocalShadowDepthBias, p.Words[G + GlobalsLayout.LocalShadowBias]);
        Assert.Equal(FrameBuilder.LocalShadowSlopeBias, p.Words[G + GlobalsLayout.LocalShadowBias + 1]);
        Assert.Equal(2, p.Words[G + GlobalsLayout.LocalShadowBias + 2]);
        Assert.Equal(FrameBuilder.LocalShadowFilterRadius, p.Words[G + GlobalsLayout.LocalShadowBias + 3]);
        // The spot's texel width per metre matches its projection: 2 tan(fov / 2) / size.
        var clip = Vector4.Transform(new Vector4(.1f, 4, 0, 1), p.ShadowPassMatrix(0));   // 1 m below the lamp, 10 cm aside
        var tan = .1f / new Vector2(clip.X / clip.W, clip.Y / clip.W).Length();
        Assert.Equal(2 * tan / 1024, p.Words[p.LocalLight(0) + 15], 5);
    }
}
