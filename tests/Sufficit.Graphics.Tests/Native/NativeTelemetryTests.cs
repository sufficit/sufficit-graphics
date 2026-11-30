using System.Diagnostics;
using System.Diagnostics.Metrics;
using Sufficit.Graphics.WebGpu.Native;
using Xunit.Abstractions;

namespace Sufficit.Graphics.Tests;

// C18 T7 on the GPU: the native renderer traces loads, uploads and renders and records GPU time per frame.
[Trait(TestCategory.Name, TestCategory.Gpu)]
[Collection(GpuCollection.Name)]
public class NativeTelemetryTests(ITestOutputHelper output)
{
    [SkippableFact]
    public void LoadsRendersAndGpuTimeAreRecorded()
    {
        var names = new List<string>();
        var gpu = new List<double>();
        using var activities = new ActivityListener
        {
            ShouldListenTo = source => source.Name == GraphicsTelemetry.Name,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = activity => { lock (names) names.Add(activity.OperationName); }
        };
        ActivitySource.AddActivityListener(activities);
        using var meters = new MeterListener
        {
            InstrumentPublished = (instrument, l) => { if (instrument.Meter.Name == GraphicsTelemetry.Name && instrument.Name == "graphics.frame.gpu") l.EnableMeasurementEvents(instrument); }
        };
        meters.SetMeasurementEventCallback<double>((_, value, _, _) => { lock (gpu) gpu.Add(value); });
        meters.Start();
        using var renderer = NativeGpu.Create(output, new NativeRendererOptions { SampleCount = 1, ShadowMapSize = 512, GpuTiming = true });
        renderer.Load(TestScenes.Everything());
        for (var i = 0; i < 4; i++) { renderer.Render(96, 64, .1); Thread.Sleep(20); }
        lock (names)
        {
            output.WriteLine(string.Join(", ", names.Distinct()));
            Assert.Contains("graphics.load", names);
            Assert.Contains("graphics.upload", names);
            Assert.Contains("graphics.environment.prepare", names);
            Assert.Equal(4, names.Count(n => n == "graphics.render"));
        }
        if (renderer.GpuTimingSupported) lock (gpu) { output.WriteLine($"GPU ms: {string.Join(", ", gpu)}"); Assert.NotEmpty(gpu); }
    }
}
