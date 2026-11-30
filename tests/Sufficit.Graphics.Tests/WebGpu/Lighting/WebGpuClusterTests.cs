using System.Diagnostics;
using System.Numerics;
using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.WebGpu;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

// C15k: clustered forward lighting, light lists built in C#.
public class WebGpuClusterTests(ITestOutputHelper output)
{
    private const int G = FrameBuilder.HeaderWords;

    // A plaza with a grid of coloured point lights (and a few spot lights) over pillars.
    internal static Scene Plaza(int side, int spots = 0)
    {
        var scene = new Scene();
        scene.Add(new Node("ground") { Mesh = MeshBuilder.ToMesh("g", MeshBuilder.Plane(side * 3 + 10, side * 3 + 10)) });
        var pillar = MeshBuilder.ToMesh("p", MeshBuilder.Box(new(.4f, 2, .4f)));
        for (var i = 0; i < side * side; i++)
        {
            var (x, z) = ((i % side - (side - 1) / 2f) * 3, (i / side - (side - 1) / 2f) * 3);
            scene.Add(new Node("pillar") { Translation = new(x + 1.5f, 1, z + 1.5f), Mesh = pillar });
            scene.Add(new Node("lamp")
            {
                Translation = new(x, .8f, z),
                Light = new Light { Kind = LightKind.Point, Color = new((i % 3) / 2f, (i % 5) / 4f, 1), Intensity = 6, Range = 4 },
            });
        }
        for (var s = 0; s < spots; s++)
            scene.Add(new Node("spot")
            {
                Translation = new(s * 4 - spots * 2, 6, 0),
                Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2),
                Light = new Light { Kind = LightKind.Spot, Intensity = 80, Range = 10, OuterConeAngle = .5f },
            });
        return scene;
    }

    private static readonly OrbitCamera Camera = new() { Target = Vector3.Zero, Radius = 22, Beta = .9f, Near = .1f, Far = 400 };

    [Fact]
    public void EveryLightReachingAPointIsListedInItsCluster()
    {
        var scene = Plaza(8, spots: 3);
        var builder = new FrameBuilder(scene, new GpuResources(scene));
        var p = new PacketReader(builder.Build(Camera, 1.5f, new SceneLighting()));
        Assert.Equal(67, p.Header(30));                  // 64 point lights and 3 spots, beyond the 8 globals slots
        Assert.Equal(16, p.Header(31));
        Assert.True(p.Header(32) > LightClusters.Count);
        Assert.Equal(0, p.Words[G + GlobalsLayout.Params + 2]);   // no directional light
        Assert.Equal(67, p.Words[G + GlobalsLayout.ClusterParams + 3]);
        Assert.Equal(1, p.Words[G + GlobalsLayout.ClusterDepth + 2]);
        var clusters = builder.Clusters;
        var viewProj = Camera.View * Camera.ReversedProjection(1.5f);
        var lights = scene.Nodes.Where(n => n.Light is not null).ToArray();
        var random = new Random(5);
        var (checkedPoints, listed) = (0, 0);
        for (var sample = 0; sample < 4000; sample++)
        {
            var point = new Vector3(random.NextSingle() * 34 - 17, random.NextSingle() * 3, random.NextSingle() * 34 - 17);
            var clip = Vector4.Transform(new Vector4(point, 1), viewProj);
            if (clip.W <= 0 || MathF.Abs(clip.X / clip.W) > 1 || MathF.Abs(clip.Y / clip.W) > 1) continue;
            var tx = Math.Clamp((int)MathF.Floor((clip.X / clip.W * .5f + .5f) * LightClusters.TilesX), 0, LightClusters.TilesX - 1);
            var ty = Math.Clamp((int)MathF.Floor((clip.Y / clip.W * .5f + .5f) * LightClusters.TilesY), 0, LightClusters.TilesY - 1);
            var slice = (int)MathF.Floor(MathF.Log(Math.Max(clip.W, clusters.Near) / clusters.Near) * clusters.SliceScale);
            var reached = lights.Select((node, index) => (node, index)).Where(l => l.node.Light!.Kind == LightKind.Point
                && Vector3.Distance(l.node.Translation, point) < l.node.Light.Range).Select(l => (uint)l.index).ToArray();
            if (slice >= LightClusters.Slices) { Assert.Empty(reached); continue; }
            var (_, inCluster) = p.Cluster(tx + LightClusters.TilesX * (ty + LightClusters.TilesY * slice));
            Assert.All(reached, light => Assert.Contains(light, inCluster));
            checkedPoints++;
            listed += inCluster.Length;
        }
        Assert.True(checkedPoints > 1000);
        // Clusters stay selective: far fewer lights per cluster than in the scene.
        output.WriteLine($"{checkedPoints} points, {(double)listed / checkedPoints:0.0} lights per cluster on average, {p.Header(32)} cluster words");
        Assert.InRange((double)listed / checkedPoints, .5, 12);
    }

    [Fact]
    public void LightsAndClustersAreSentOnlyWhenTheyChange()
    {
        var scene = Plaza(4);
        var builder = new FrameBuilder(scene, new GpuResources(scene));
        var camera = new OrbitCamera { Target = Vector3.Zero, Radius = 12, Beta = 1, Far = 200 };
        // Without shadow budgets (which follow the camera and are part of each light's words).
        var lighting = new SceneLighting { PointShadows = 0 };
        var first = new PacketReader(builder.Build(camera, 1.5f, lighting));
        Assert.Equal(16, first.Header(30));
        Assert.True(first.Header(32) > 0);
        var steady = new PacketReader(builder.Build(camera, 1.5f, lighting));
        Assert.Equal(0, steady.Header(30));
        Assert.Equal(0, steady.Header(32));
        // The camera moves: new clusters, same lights.
        camera.Alpha += .3f;
        var orbit = new PacketReader(builder.Build(camera, 1.5f, lighting));
        Assert.Equal(0, orbit.Header(30));
        Assert.True(orbit.Header(32) > 0);
        // A light moves: both.
        scene.Nodes.First(n => n.Light is not null).Translation += Vector3.UnitX;
        var moved = new PacketReader(builder.Build(camera, 1.5f, lighting));
        Assert.Equal(16, moved.Header(30));
        Assert.True(moved.Header(32) > 0);
        // The executor lost its copy: everything again.
        var full = new PacketReader(builder.Build(camera, 1.5f, lighting, full: true));
        Assert.Equal(16, full.Header(30));
        Assert.True(full.Header(32) > 0);
    }

    [Fact]
    public void DirectionalLightsStayInTheGlobalsAndKeepTheCascades()
    {
        var scene = Plaza(2);
        scene.Add(new Node("sun") { Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -1), Light = new Light { Kind = LightKind.Directional, Intensity = 2 } });
        var p = new PacketReader(new FrameBuilder(scene, new GpuResources(scene)).Build(Camera, 1.5f, new SceneLighting()));
        Assert.Equal(1, p.Words[G + GlobalsLayout.Params + 2]);
        Assert.Equal(0, p.Words[G + GlobalsLayout.Params + 3]);    // the sun casts the cascades
        Assert.Equal(0, p.Words[G + GlobalsLayout.Lights + 3]);    // directional kind
        Assert.Equal(4, p.Header(30));
        Assert.True(p.Header(21) > 0);
    }

    [Fact]
    public void SteadyFramesWithManyLightsAllocateAlmostNothing()
    {
        var bytes = FrameAllocationTests.BytesPerFrame(Plaza(8, spots: 3), Camera, new SceneLighting { Environment = null });
        output.WriteLine($"67 lights: {bytes} bytes allocated per frame");
        Assert.InRange(bytes, 0, 4096);
    }

    [Trait(TestCategory.Name, TestCategory.Benchmark)]
    [Theory]
    [InlineData(8)]
    [InlineData(16)]
    public void ManyLightsFrame(int side)
    {
        var scene = Plaza(side, spots: 4);
        var builder = new FrameBuilder(scene, new GpuResources(scene));
        var lighting = new SceneLighting { Environment = null };
        var camera = new OrbitCamera { Target = Vector3.Zero, Radius = side * 3, Beta = .9f, Near = .1f, Far = 400 };
        var first = builder.Build(camera, 1.5f, lighting).Length;
        var clock = Stopwatch.StartNew();
        var (moving, steady) = (0, 0);
        for (var i = 0; i < 20; i++)
        {
            // Orbit: the clusters change every frame.
            camera.Alpha += .01f;
            moving = builder.BuildPacket(camera, 1.5f, lighting).Count;
        }
        var ms = clock.Elapsed.TotalMilliseconds / 20;
        steady = builder.BuildPacket(camera, 1.5f, lighting).Count;
        output.WriteLine($"{side * side + 4} lights: first packet {first / 1024.0:0.0} KiB, orbiting {moving / 1024.0:0.0} KiB, steady {steady / 1024.0:0.0} KiB, " +
            $"{ms:0.00} ms per orbiting frame build, {builder.Clusters.Length} cluster words");
        Assert.True(steady < moving);
    }
}
