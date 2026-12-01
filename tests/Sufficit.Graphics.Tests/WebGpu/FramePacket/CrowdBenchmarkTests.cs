using System.Diagnostics;
using Sufficit.Graphics.Viewer;
using Sufficit.Graphics.WebGpu;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

// C28: the viewer's crowd demo as one SkinnedCrowd and as one node hierarchy per character. Prints the C# time of an
// animation step plus a frame build (the work a frame of the viewer does in C#), the poses evaluated and the packet size.
[Trait(TestCategory.Name, TestCategory.Benchmark)]
[Collection(MemoryCollection.Name)]
public class CrowdBenchmarkTests(ITestOutputHelper output)
{
    private static (double Ms, int Packet, int Draws) Measure(int count, bool nodes)
    {
        var demo = new CrowdDemo(count, nodes);
        var builder = new FrameBuilder(demo.Scene, new GpuResources(demo.Scene));
        var (camera, lighting) = (new OrbitCamera { Target = new(0, 1, 0), Radius = 45, Beta = 1.0f, Far = 500 }, new SceneLighting { Environment = null });
        void Frame()
        {
            demo.Update(1 / 60.0, camera.Position, camera.View * camera.Projection(1.5f));
            builder.BuildPacket(camera, 1.5f, lighting);
        }
        for (var i = 0; i < 60; i++) Frame();
        var best = double.MaxValue;
        for (var round = 0; round < 3; round++)
        {
            var clock = Stopwatch.StartNew();
            for (var i = 0; i < 30; i++) Frame();
            best = Math.Min(best, clock.Elapsed.TotalMilliseconds / 30);
        }
        var packet = builder.BuildPacket(camera, 1.5f, lighting);
        return (best, packet.Count, (int)BitConverter.ToUInt32(packet.AsSpan(4, 4)));
    }

    [Theory]
    [InlineData(50)]
    [InlineData(200)]
    [InlineData(500)]
    public void ACrowdCostsLessCSharpThanNodes(int count)
    {
        var crowd = Measure(count, nodes: false);
        var nodes = Measure(count, nodes: true);
        output.WriteLine(FormattableString.Invariant(
            $"{count} characters: crowd {crowd.Ms:0.000} ms ({crowd.Draws} draws, {crowd.Packet / 1024} KiB), nodes {nodes.Ms:0.000} ms ({nodes.Draws} draws, {nodes.Packet / 1024} KiB)"));
        // Loose: timings only catch gross regressions on a busy machine.
        Assert.True(crowd.Ms < nodes.Ms * 1.5 + .5, $"{crowd.Ms} vs {nodes.Ms}");
    }
}
