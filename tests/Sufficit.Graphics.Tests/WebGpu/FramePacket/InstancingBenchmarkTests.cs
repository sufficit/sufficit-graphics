using System.Diagnostics;
using Sufficit.Graphics.WebGpu;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

// C20 V1: the same 10,000 trees as nodes and as instances of one node. Prints C# time per frame (still and orbiting),
// allocations, packet sizes and the memory the scene and the builder hold.
[Trait(TestCategory.Name, TestCategory.Benchmark)]
[Collection(MemoryCollection.Name)]
public partial class InstancingBenchmarkTests(ITestOutputHelper output)
{
    private const int Trees = 10_000;

    private static Result Measure(Func<Scene> create)
    {
        GC.Collect();
        var before = GC.GetTotalMemory(true);
        var scene = create();
        var builder = new FrameBuilder(scene, new GpuResources(scene));
        var (camera, lighting) = (new OrbitCamera { Radius = 120, Beta = 1.1f, Far = 1000 }, new SceneLighting { Environment = null });
        var first = builder.Build(camera, 1.5f, lighting).Length;
        var quiet = builder.BuildPacket(camera, 1.5f, lighting);
        var draws = (int)BitConverter.ToUInt32(quiet.AsSpan(4, 4));
        var held = GC.GetTotalMemory(true) - before;
        for (var i = 0; i < 30; i++) builder.BuildPacket(camera, 1.5f, lighting);
        var clock = Stopwatch.StartNew();
        for (var i = 0; i < 20; i++) builder.BuildPacket(camera, 1.5f, lighting);
        var still = clock.Elapsed.TotalMilliseconds / 20;
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        clock.Restart();
        for (var i = 0; i < 20; i++) { camera.Alpha += .01f; builder.BuildPacket(camera, 1.5f, lighting); }
        var orbit = clock.Elapsed.TotalMilliseconds / 20;
        var bytes = (GC.GetAllocatedBytesForCurrentThread() - allocated) / 20;
        GC.KeepAlive(scene);
        return new Result(still, orbit, bytes, first, quiet.Count, held, draws);
    }

    [Fact]
    public void InstancesCostLessThanOneNodePerInstance()
    {
        var nodes = Measure(() => InstancedScenes.Nodes(Trees));
        var instances = Measure(() => InstancedScenes.Instances(Trees));
        foreach (var (name, r) in new[] { ("nodes", nodes), ("instances", instances) })
            output.WriteLine(FormattableString.Invariant(
                $"{Trees} trees as {name}: {r.Draws} draws, still {r.StillMs:0.00} ms, orbiting {r.OrbitMs:0.00} ms, {r.Bytes} B allocated per frame, first packet {r.FirstPacket / 1024} KiB, quiet packet {r.QuietPacket / 1024} KiB, {r.Held / 1048576.0:0.0} MiB held"));
        Assert.Equal(nodes.Draws, instances.Draws);
        Assert.Equal(nodes.FirstPacket, instances.FirstPacket);
        Assert.Equal(nodes.QuietPacket, instances.QuietPacket);
        Assert.InRange(instances.Bytes, 0, 4096);
        Assert.True(instances.Held < nodes.Held, $"{instances.Held} vs {nodes.Held}");
        // Loose: timings only catch gross regressions on a busy machine.
        Assert.True(instances.StillMs < nodes.StillMs * 1.5 + 1, $"{instances.StillMs} vs {nodes.StillMs}");
    }
}
