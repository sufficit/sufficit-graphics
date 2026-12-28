using System.Runtime.InteropServices;
using Sufficit.Graphics.WebGpu;
using Sufficit.Graphics.WebGpu.Native;

namespace Sufficit.Graphics.Tests;

// C18 T3: C# asks for GPU timing in the header, owns the pass table and sums the executors' raw (kind, ns) pairs.
public class GpuTimingTests
{
    private static byte[] Packet(bool timing)
    {
        var scene = TestScenes.Everything();
        var frame = new FrameBuilder(scene, new GpuResources(scene, scene.Water), scene) { GpuTiming = timing };
        return frame.Build(new OrbitCamera { Radius = 9, Beta = 1.15f }, 1.4f, new SceneLighting());
    }

    [Fact]
    public void TheHeaderAsksForTimingOnlyWhenTheBuilderDoes()
    {
        Assert.Equal(52, FrameBuilder.HeaderWords);
        var on = Packet(timing: true);
        var off = Packet(timing: false);
        Assert.Equal(1, new PacketReader(on).Header(38));
        Assert.Equal(0, new PacketReader(off).Header(38));
        Assert.True(new PacketLayout(MemoryMarshal.Cast<byte, uint>(on)).GpuTiming);
        Assert.False(new PacketLayout(MemoryMarshal.Cast<byte, uint>(off)).GpuTiming);
        Assert.Equal(on.Length, off.Length);
    }

    [Fact]
    public void RawPairsAreSummedByKindInKindOrder()
    {
        double[] raw = [(int)RenderPassKind.CascadeShadow, 1e6, (int)RenderPassKind.CascadeShadow, 5e5, (int)RenderPassKind.Opaque, 2e6,
            (int)RenderPassKind.Bloom, 1e5, (int)RenderPassKind.Output, 3e5, 99, 7e6];
        var (total, passes) = GpuTimings.Aggregate(raw);
        Assert.Equal(3.9, total!.Value, 6);
        Assert.Equal([RenderPassKind.CascadeShadow, RenderPassKind.Opaque, RenderPassKind.Bloom, RenderPassKind.Output], passes.Select(p => p.Kind));
        Assert.Equal(2, passes[0].Count);
        Assert.Equal(1.5, passes[0].Ms, 6);
        Assert.Equal("cascade shadow 1.50 ms ×2", passes[0].ToString());
        // An unknown kind (a newer executor) is left out of the total too; the allocation-free total counts every pair.
        Assert.Equal(10.9, GpuTimings.Total(raw), 6);
    }

    [Fact]
    public void MarkedFramesAreAveragedSoAPassThatSkipsFramesCountsItsShare()
    {
        // The far cascade (1.5 ms) runs every other frame; one frame alone would read 1.0 or 2.5 ms.
        double[] raw = [GpuTimings.FrameMark, 0, (int)RenderPassKind.CascadeShadow, 1e6, (int)RenderPassKind.CascadeShadow, 1.5e6, (int)RenderPassKind.Opaque, 4e6,
            GpuTimings.FrameMark, 0, (int)RenderPassKind.CascadeShadow, 1e6, (int)RenderPassKind.Opaque, 6e6];
        var (total, passes) = GpuTimings.Aggregate(raw);
        Assert.Equal(6.75, total!.Value, 6);
        Assert.Equal([RenderPassKind.CascadeShadow, RenderPassKind.Opaque], passes.Select(p => p.Kind));
        Assert.Equal((2, 1), (passes[0].Count, passes[1].Count));
        Assert.Equal(1.75, passes[0].Ms, 6);
        Assert.Equal(5, passes[1].Ms, 6);
        Assert.Equal(0, GpuTimings.MeanFrames % CascadeShadows.MaxInterval);
    }

    [Fact]
    public void TheWorkerHostSendsEveryOptionTheExecutorReads()
    {
        // The Blazor host serializes an object and the worker host writes JSON by hand: a field missing there reads as
        // undefined in the executor (a frame mark of null once broke every statistics call of a worker).
        var script = File.ReadAllText(Path.Combine(RepositoryPaths.Root, "src", "Sufficit.Graphics.WebGpu", "wwwroot", "sufficit-graphics-webgpu.js"));
        var read = System.Text.RegularExpressions.Regex.Matches(script, @"\boptions\??\.([a-zA-Z]+)").Select(m => m.Groups[1].Value).Distinct().ToArray();
        Assert.Contains("timingFrameMark", read);
        using var json = System.Text.Json.JsonDocument.Parse(ExecutorOptionsJson.Write(new WebGpuViewOptions { GpuTiming = true }, 1));
        Assert.All(read, name => Assert.True(json.RootElement.TryGetProperty(name, out _), name));
        Assert.Equal(GpuTimings.MeanFrames, json.RootElement.GetProperty("timingFrames").GetInt32());
        Assert.Equal(GpuTimings.FrameMark, json.RootElement.GetProperty("timingFrameMark").GetInt32());
    }

    [Fact]
    public void NoDataMeansNullNotZero()
    {
        Assert.Null(GpuTimings.Aggregate(null).Total);
        Assert.Null(GpuTimings.Aggregate([]).Total);
        Assert.Empty(GpuTimings.Aggregate([]).Passes);
    }

    [Fact]
    public void ThePassTableNamesEveryKind()
    {
        var kinds = Enum.GetValues<RenderPassKind>();
        Assert.Equal(kinds.Length, GpuTimings.PassLabels.Length);
        var names = GpuTimings.PassKinds.GetType().GetProperties().ToDictionary(p => p.Name, p => (int)p.GetValue(GpuTimings.PassKinds)!);
        foreach (var kind in kinds) Assert.Equal((int)kind, names[kind.ToString()]);
    }
}
