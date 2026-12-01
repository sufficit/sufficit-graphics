using System.Diagnostics;
using Sufficit.Graphics.WebGpu;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

/// <summary>
/// C27: CPU cost of the procedural sky. The atmosphere tables are built once per haze and ground albedo; an environment is
/// generated when the sun or moon moved past the update angle. Loose ceilings: the numbers are for the record (WebAssembly
/// interpreted runs several times slower; AOT about twice this).
/// </summary>
[Trait(TestCategory.Name, TestCategory.Benchmark)]
public class SkyBenchmarkTests(ITestOutputHelper output)
{
    [Fact]
    public void TheSkyIsCheapEnoughToGenerateWhileTheSunMoves()
    {
        var clock = Stopwatch.StartNew();
        // A haze no other test uses, so the tables are built here.
        var atmosphere = SkyAtmosphere.For(1.2345f, new System.Numerics.Vector3(.31f));
        atmosphere.SkyIrradiance(.5f);
        var tables = clock.Elapsed.TotalMilliseconds;
        var state = new SkyState();
        var sky = new Sky { TimeOfDay = 9, Haze = 1.2345f, GroundAlbedo = new(.31f) };
        state.Advance(sky, 0, exact: true);
        var times = new List<double>();
        for (var i = 0; i < 12; i++)
        {
            sky.TimeOfDay += .1f;
            state.Advance(sky, 1, exact: true);
            times.Add(state.LastGenerationMs);
        }
        times.Sort();
        var frame = Stopwatch.StartNew();
        for (var i = 0; i < 1000; i++) state.Advance(sky, 1 / 60.0, exact: false);
        output.WriteLine($"atmosphere tables {tables:0.0} ms; environment {times[times.Count / 2]:0.0} ms median, {times[^1]:0.0} ms worst; steady frame {frame.Elapsed.TotalMilliseconds:0.00} µs");
        Assert.True(times[times.Count / 2] < 1000, "generation");
        Assert.True(frame.Elapsed.TotalMilliseconds < 1000, "1000 steady frames");
    }
}
