using System.Diagnostics.Metrics;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

// C18 leftover: observable gauges for resident GPU memory, draws and instances, one measurement per live renderer.
public class RendererGaugeTests
{
    [Fact]
    public void EveryTrackedRendererIsMeasuredWithItsKindAndId()
    {
        var renderer = new FakeRendererGauges(4242, 123456, 17, 9);
        WebGpuTelemetry.Track(renderer);
        try
        {
            var seen = Collect(4242);
            Assert.Equal(123456, seen["graphics.memory.resident"]);
            Assert.Equal(17, seen["graphics.draws"]);
            Assert.Equal(9, seen["graphics.instances"]);
        }
        finally { WebGpuTelemetry.Untrack(renderer); }
        Assert.Empty(Collect(4242));
    }

    // Values of the gauges for the renderer with this id (other tests may track renderers of their own meanwhile).
    internal static Dictionary<string, long> Collect(int id, string kind = "fake")
    {
        var seen = new Dictionary<string, long>();
        using var listener = new MeterListener
        {
            InstrumentPublished = (instrument, l) => { if (instrument.Meter.Name == GraphicsTelemetry.Name && instrument is ObservableGauge<long>) l.EnableMeasurementEvents(instrument); }
        };
        listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) =>
        {
            var (k, i) = (default(object), default(object));
            foreach (var tag in tags)
                if (tag.Key == "renderer") k = tag.Value;
                else if (tag.Key == "renderer.id") i = tag.Value;
            if ((string?)k == kind && i is int found && found == id) seen[instrument.Name] = value;
        });
        listener.Start();
        listener.RecordObservableInstruments();
        return seen;
    }
}
