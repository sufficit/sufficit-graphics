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
        var slots = Enumerable.Range(0, 3).Select(i => (int)p.Words[G + 52 + i * 16 + 14]).OrderBy(s => s).ToArray();
        Assert.Equal([1, 2, 3], slots);
        // Each spot pass looks down at its own crate and draws casters; its matrix is also in the globals.
        var counts = Enumerable.Range(0, p.ShadowPasses).Select(i => (int)p.U(p.ShadowCountsOffset + i)).ToArray();
        for (var s = 0; s < 3; s++)
        {
            Assert.True(counts[s] > 0);
            var light = G + 52 + s * 16;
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
        var slots = Enumerable.Range(0, 4).Select(i => p.Words[G + 52 + i * 16 + 14]).ToArray();
        Assert.Equal(0, slots[0]);                        // weakest
        Assert.Equal(1, slots[1]);                        // strongest on screen first
        Assert.Equal(2, slots[2]);
        Assert.Equal(0, slots[3]);                        // 400 m behind the camera
        var none = new PacketReader(new FrameBuilder(scene, new GpuResources(scene)).Build(camera, 1, new SceneLighting { SpotShadows = 0 }));
        Assert.Equal(0, none.Header(27));
        Assert.Equal(1, none.Header(29));
        Assert.Equal(0, none.Words[G + GlobalsLayout.SpotShadowParams]);
    }

    [Fact]
    public void SpotBoundsEncloseTheCone()
    {
        foreach (var angle in new[] { .2f, .6f, 1f, 1.5f })
        {
            var (center, radius) = FrameBuilder.SpotBounds(Vector3.Zero, -Vector3.UnitY, 10, angle);
            Assert.True(Vector3.Distance(center, Vector3.Zero) <= radius + 1e-3f);
            Assert.True(Vector3.Distance(center, -Vector3.UnitY * 10) <= radius + 1e-3f);
            var rim = new Vector3(MathF.Sin(angle), -MathF.Cos(angle), 0) * 10;
            Assert.True(Vector3.Distance(center, rim) <= radius + 1e-3f);
        }
    }
}
