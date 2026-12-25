using System.Diagnostics;
using System.Diagnostics.Metrics;
using Sufficit.Graphics.Formats.Gltf;
using Sufficit.Graphics.WebGpu;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

// C18 T7: Meter and ActivitySource "Sufficit.Graphics"; per-frame instruments allocate nothing, even while listened to.
// Runs alone: its listeners are process-wide, and a listened activity allocates in the allocation tests of other classes.
[Collection(MemoryCollection.Name)]
public class GraphicsTelemetryTests(ITestOutputHelper output)
{
    private static long _builds, _bytes, _diagnostics;
    private static double _buildMs;

    private static MeterListener Listen()
    {
        var listener = new MeterListener
        {
            InstrumentPublished = (instrument, l) => { if (instrument.Meter.Name == GraphicsTelemetry.Name) l.EnableMeasurementEvents(instrument); }
        };
        listener.SetMeasurementEventCallback<double>(static (instrument, value, _, _) =>
        {
            if (instrument.Name == "graphics.frame.build") { Interlocked.Increment(ref _builds); _buildMs += value; }
        });
        listener.SetMeasurementEventCallback<long>(static (instrument, value, tags, _) =>
        {
            if (instrument.Name == "graphics.packet.bytes") Interlocked.Add(ref _bytes, value);
            else if (instrument.Name == "graphics.diagnostics" && tags.Length == 1 && (string?)tags[0].Value == nameof(WebGpuDiagnosticCode.MemoryBudgetExceeded))
                Interlocked.Add(ref _diagnostics, value);
        });
        listener.Start();
        return listener;
    }

    [Fact]
    public void SteadyFramesAreMeasuredWithoutAllocating()
    {
        using var listener = Listen();
        var scene = TestScenes.Forest(500);
        var camera = new OrbitCamera { Target = new(0, 1, 0), Radius = 25, Beta = 1.2f, Far = 500 };
        var lighting = new SceneLighting { Environment = null };
        var builder = new FrameBuilder(scene, new GpuResources(scene, scene.Water));
        for (var i = 0; i < 5; i++) WebGpuTelemetry.Build(builder, camera, 1.5f, lighting, false);
        var (builds, bytes) = (Interlocked.Read(ref _builds), Interlocked.Read(ref _bytes));
        long Least(Action frame)
        {
            var least = long.MaxValue;
            for (var round = 0; round < 3; round++)
            {
                var before = GC.GetAllocatedBytesForCurrentThread();
                for (var i = 0; i < 20; i++) frame();
                least = Math.Min(least, (GC.GetAllocatedBytesForCurrentThread() - before) / 20);
            }
            return least;
        }
        var measured = Least(() => WebGpuTelemetry.Build(builder, camera, 1.5f, lighting, false));
        // The builder alone (FrameAllocationTests holds it under 4 KiB): the instruments must add nothing to it.
        var plain = Least(() => builder.BuildPacket(camera, 1.5f, lighting, false));
        output.WriteLine($"{measured} bytes per measured frame, {plain} without telemetry; {_builds} builds, {_buildMs:0.0} ms in total");
        Assert.True(Interlocked.Read(ref _builds) >= builds + 60);
        Assert.True(Interlocked.Read(ref _bytes) > bytes);
        Assert.InRange(measured - plain, long.MinValue, 16);
        Assert.InRange(measured, 0, 4096);
    }

    [Fact]
    public void DiagnosticsAreCountedByCode()
    {
        using var listener = Listen();
        var before = Interlocked.Read(ref _diagnostics);
        var log = new DiagnosticLog();
        var report = new WebGpuDiagnostic(WebGpuDiagnosticCode.MemoryBudgetExceeded, WebGpuDiagnosticSeverity.Warning, WebGpuDiagnosticSource.Native, "telemetry test");
        log.Report(report);
        log.Report(report, count: 4);
        Assert.Equal(4, Interlocked.Read(ref _diagnostics) - before);
    }

    [Fact]
    public void ReadsAreTraced()
    {
        var names = new List<string>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == GraphicsTelemetry.Name,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = activity => { lock (names) names.Add(activity.OperationName); }
        };
        ActivitySource.AddActivityListener(listener);
        GltfReader.Read(GltfWriter.ToGlb(TestScenes.Box()));
        EnvironmentUpload.Prepare(Assets.EnvironmentMap.Neutral());
        lock (names)
        {
            Assert.Contains("graphics.gltf.read", names);
            Assert.Contains("graphics.environment.prepare", names);
        }
    }
}
