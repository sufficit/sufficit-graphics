using System.Numerics;
using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

// C25: a per-pixel light limit. Each cluster lists at most N point and spot lights, the most significant chosen in C#; the
// desktop default has no limit and leaves the clusters as they were.
public class LightLimitTests
{
    private static readonly OrbitCamera Camera = new() { Target = Vector3.Zero, Radius = 12, Beta = .9f, Near = .1f, Far = 400 };

    // Eight overlapping point lights around the origin; light i is 0.3 i metres from it, with intensity `intensity(i)`.
    private static Scene Cluster(Func<int, float> intensity, float? range = 6)
    {
        var scene = new Scene();
        scene.Add(new Node("ground") { Mesh = MeshBuilder.ToMesh("g", MeshBuilder.Plane(20, 20)) });
        for (var i = 0; i < 8; i++)
        {
            var angle = i * MathF.PI / 4;
            scene.Add(new Node($"lamp{i}")
            {
                Translation = new(MathF.Cos(angle) * .3f * i, .5f, MathF.Sin(angle) * .3f * i),
                Light = new Light { Kind = LightKind.Point, Intensity = intensity(i), Range = range },
            });
        }
        return scene;
    }

    private static (FrameBuilder Frame, PacketReader Packet) Build(Scene scene, SceneLighting lighting, RenderQuality? quality = null)
    {
        var frame = new FrameBuilder(scene, new GpuResources(scene)) { Quality = quality };
        return (frame, new PacketReader(frame.Build(Camera, 1.5f, lighting)));
    }

    // Every cluster's list from the builder's copy: (count, lights).
    private static (int Count, uint[] Lights)[] Lists(LightClusters clusters)
    {
        var data = clusters.Data.ToArray();
        return [.. Enumerable.Range(0, LightClusters.Count).Select(c => ((int)(data[c] & 255), data.AsSpan((int)(data[c] >> 8), (int)(data[c] & 255)).ToArray()))];
    }

    [Fact]
    public void WithoutALimitTheClustersAreUnchanged()
    {
        var scene = WebGpuClusterTests.Plaza(8, spots: 3);
        var (unlimited, _) = Build(scene, new SceneLighting());
        var (generous, _) = Build(scene, new SceneLighting { MaxLightsPerPixel = LightClusters.MaxPerCluster });
        Assert.Equal(unlimited.Clusters.Data.ToArray(), generous.Clusters.Data.ToArray());
        Assert.True(Lists(unlimited.Clusters).Max(l => l.Count) > 4);
        Assert.Equal(0, FrameBuilder.LightsPerPixel(new SceneLighting(), RenderQualityDecision.Decide(new WebGpuViewOptions(), "amd rdna-2", null)));
    }

    [Fact]
    public void EachClusterKeepsTheStrongestLightsInLightOrder()
    {
        // Equal distance ranks by intensity: lights 1, 3, 5 and 7 are the strong ones (no range window, which would make
        // every light negligible in the farthest clusters).
        var scene = Cluster(i => i % 2 == 1 ? 40 : 4, range: null);
        foreach (var node in scene.Nodes.Where(n => n.Light is not null)) node.Translation = new(0, .5f, 0);
        var (frame, packet) = Build(scene, new SceneLighting { MaxLightsPerPixel = 4 });
        var lists = Lists(frame.Clusters);
        Assert.Contains(lists, l => l.Count == 4);
        Assert.All(lists, l => Assert.InRange(l.Count, 0, 4));
        Assert.All(lists.Where(l => l.Count == 4), l => Assert.Equal([1u, 3u, 5u, 7u], l.Lights));
        // The lists are packed after the grid, in cluster order, and the packet carries exactly them.
        var offset = (uint)LightClusters.Count;
        for (var c = 0; c < LightClusters.Count; c++)
        {
            Assert.Equal(offset, frame.Clusters.Data[c] >> 8);
            offset += frame.Clusters.Data[c] & 255;
        }
        Assert.Equal((int)offset, frame.Clusters.Length);
        Assert.Equal(frame.Clusters.Length, packet.Header(32));
    }

    [Fact]
    public void EqualLightsRankByDistanceToTheCluster()
    {
        var (frame, _) = Build(Cluster(_ => 10), new SceneLighting { MaxLightsPerPixel = 2 });
        // The two lights nearest the origin (0 and 1, 0 and 0.3 m away) win wherever the origin's cluster is.
        var viewProj = Camera.View * Camera.ReversedProjection(1.5f);
        var clip = Vector4.Transform(new Vector4(0, .5f, 0, 1), viewProj);
        var (tx, ty) = ((int)((clip.X / clip.W * .5f + .5f) * LightClusters.TilesX), (int)((clip.Y / clip.W * .5f + .5f) * LightClusters.TilesY));
        var slice = frame.Clusters.Slice(clip.W);
        var (count, lights) = Lists(frame.Clusters)[tx + LightClusters.TilesX * (ty + LightClusters.TilesY * slice)];
        Assert.Equal(2, count);
        Assert.Equal([0u, 1u], lights);
    }

    [Fact]
    public void SignificanceFollowsDistanceRangeAndCone()
    {
        // A 1 m cluster box 5 m in front of the view.
        var (min, max) = (new Vector3(-.5f, -.5f, -5.5f), new Vector3(.5f, .5f, -4.5f));
        var point = new ClusterLight(Vector3.Zero, Vector3.Zero, 10, 0, -1, -1);
        var near = LightClusters.Significance(point, new(0, 0, -3), Vector3.Zero, min, max);
        var far = LightClusters.Significance(point, new(0, 0, 1), Vector3.Zero, min, max);
        Assert.Equal(10f / 4, near, 4);                       // 2 m to the centre
        Assert.Equal(10f / 36, far, 4);
        // Inside the box the distance is never taken below half the diagonal (0.75 m² here).
        Assert.Equal(10f / .75f, LightClusters.Significance(point, new(0, 0, -5), Vector3.Zero, min, max), 4);
        // The range window: nothing beyond the range, full weight close by.
        Assert.Equal(0, LightClusters.Significance(point with { Range = 4 }, new(0, 0, 1), Vector3.Zero, min, max));
        Assert.True(LightClusters.Significance(point with { Range = 40 }, new(0, 0, 1), Vector3.Zero, min, max) > far * .99f);
        // A spot facing the cluster counts fully; facing away, a quarter.
        var spot = point with { CosInner = MathF.Cos(.3f), CosOuter = MathF.Cos(.5f) };
        var facing = LightClusters.Significance(spot, new(0, 0, -3), -Vector3.UnitZ, min, max);
        var away = LightClusters.Significance(spot, new(0, 0, -3), Vector3.UnitZ, min, max);
        Assert.Equal(near, facing, 4);
        Assert.Equal(near / 4, away, 4);
    }

    [Fact]
    public void TheMobileProfileLimitsLightsAndTheSmallerLimitWins()
    {
        var mobile = RenderQualityDecision.Decide(new WebGpuViewOptions(), "arm bifrost", null);
        Assert.Equal(8, mobile.MaxLightsPerPixel);
        Assert.Contains(", 8 lights per pixel", mobile.Summary, StringComparison.Ordinal);
        Assert.Equal(8, FrameBuilder.LightsPerPixel(new SceneLighting(), mobile));
        Assert.Equal(2, FrameBuilder.LightsPerPixel(new SceneLighting { MaxLightsPerPixel = 2 }, mobile));
        Assert.Equal(8, FrameBuilder.LightsPerPixel(new SceneLighting { MaxLightsPerPixel = 9 }, mobile));
        Assert.Equal(9, FrameBuilder.LightsPerPixel(new SceneLighting { MaxLightsPerPixel = 9 }, null));
        Assert.Equal(0, RenderQualityDecision.Decide(new WebGpuViewOptions { Mobile = new MobileQuality { MaxLightsPerPixel = 0 } }, "arm bifrost", null).MaxLightsPerPixel);
        var (frame, _) = Build(WebGpuClusterTests.Plaza(8, spots: 3), new SceneLighting(), mobile with { MaxLightsPerPixel = 4 });
        Assert.InRange(Lists(frame.Clusters).Max(l => l.Count), 1, 4);
    }

    [Fact]
    public void LimitedClustersAllocateNothing()
    {
        var scene = WebGpuClusterTests.Plaza(8, spots: 3);
        var lighting = new SceneLighting { Environment = null, MaxLightsPerPixel = 3 };
        var frame = new FrameBuilder(scene, new GpuResources(scene));
        var lamps = scene.Nodes.Where(n => n.Light is not null).ToArray();
        // Lamps that move every frame: the clusters are built and limited every time.
        void Step(int i) { lamps[0].Translation = new(i % 2 * .1f, .8f, 0); frame.BuildPacket(Camera, 1.5f, lighting); }
        for (var i = 0; i < 5; i++) Step(i);
        var least = long.MaxValue;
        for (var round = 0; round < 3; round++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 20; i++) Step(i);
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.Equal(0, least);
    }
}
