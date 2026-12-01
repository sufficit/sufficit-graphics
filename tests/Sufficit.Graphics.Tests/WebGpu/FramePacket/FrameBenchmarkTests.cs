using System.Diagnostics;
using System.Runtime.InteropServices;
using Sufficit.Graphics.WebGpu;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

[Trait(TestCategory.Name, TestCategory.Benchmark)]
public class FrameBenchmarkTests(ITestOutputHelper output)
{
    private static int FirstFrameBytes, QuietFrameBytes, FirstShadowDraws;

    private static (int Draws, int Objects, int ShadowDraws, double Milliseconds) Measure(Scene scene, OrbitCamera camera)
    {
        var builder = new FrameBuilder(scene, new GpuResources(scene));
        var lighting = new SceneLighting { Environment = null };
        var first = builder.Build(camera, 1.5f, lighting); // warm-up, every slot is new
        FirstFrameBytes = first.Length;
        FirstShadowDraws = (int)MemoryMarshal.Cast<byte, uint>(first)[5];
        QuietFrameBytes = builder.Build(camera, 1.5f, lighting).Length;
        var clock = Stopwatch.StartNew();
        byte[] packet = [];
        for (var i = 0; i < 20; i++) packet = builder.Build(camera, 1.5f, lighting);
        var words = MemoryMarshal.Cast<byte, uint>(packet);
        return ((int)words[1], (int)words[2], (int)words[5], clock.Elapsed.TotalMilliseconds / 20);
    }

    [Fact]
    public void ForestFrame()
    {
        var scene = TestScenes.Forest(2000);
        var camera = new OrbitCamera { Target = new(0, 1, 0), Radius = 25, Beta = 1.2f, Far = 500 };
        var (draws, objects, shadows, ms) = Measure(scene, camera);
        output.WriteLine($"2000 trees: {draws} draws, {objects} objects re-sent, {shadows} shadow draws, {ms:0.00} ms per frame build, " +
            $"first packet {FirstFrameBytes / 1024.0:0} KiB, quiet packet {QuietFrameBytes / 1024.0:0} KiB");
        // Budgets: a regression in batching, delta packets or the frame builder fails the build. The counts and sizes are
        // deterministic and carry the weight. The time ceiling is deliberately loose (about 4.5 ms in Release on an idle
        // development machine, 45 ms in Debug on a saturated one): it only catches gross regressions.
        Assert.Equal(2, draws);                              // trunks and crowns, instanced
        Assert.Equal(0, objects);                            // nothing moved: no object is re-sent
        Assert.InRange(FirstShadowDraws, 1, 8);              // casters batched per cascade
        Assert.Equal(0, shadows);                            // C25: nothing changed, the cascades keep their maps
        Assert.InRange(FirstFrameBytes, 1, 800 * 1024);      // every slot once (706 KiB)
        Assert.InRange(QuietFrameBytes, 1, 24 * 1024);       // globals, instance indices and draws only (8 KiB; 19 before shadow map caching)
        Assert.InRange(ms, 0, 250);
    }
}
