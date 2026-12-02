using System.Text.Json;
using Sufficit.Graphics.Viewer;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

/// <summary>The diagnostics overlay a rendering worker (worker=1&amp;stats=1) writes for the page (<see cref="WorkerOverlay"/>).</summary>
public sealed class WorkerOverlayTests
{
    [Fact]
    public void TheOverlayHasTheRowsOfWebGpuDiagnostics()
    {
        var stats = new WebGpuStats("arm bifrost", 12, 58.6, 2048, Instances: 40, CSharpMs: 2, EncodeMs: 1, GpuMs: 9.25,
            Passes: [new PassTiming(RenderPassKind.Opaque, 1, 6.5)], Memory: new GpuMemory(1048576, 2097152, 0, 0, 0, 0),
            ShadowPasses: new ShadowPassCounts(2, 0));
        var lighting = new SceneLighting { DebugView = DebugView.Roughness, Bloom = 0 };
        var scene = new Scene();
        scene.Weather.FogDensity = .03f;
        using var document = JsonDocument.Parse(WorkerOverlay.Write(stats, [], [new PipelineCompilation(3, 4, 12.5, false)], lighting, scene));
        var root = document.RootElement;
        Assert.Equal("59 fps · 12 draws · C# 2.0 ms · JS 1.0 ms · GPU 9.3 ms · 2.0 KiB/frame · 3.0 MiB", root.GetProperty("line").GetString());
        var rows = root.GetProperty("rows").EnumerateArray().Select(r => (r[0].GetString(), r[1].GetString())).ToList();
        Assert.Contains(("Adapter", "arm bifrost"), rows);
        Assert.Contains(("Shadow maps", "2 drawn · 0 cached"), rows);
        Assert.Contains(("GPU", "9.3 ms (timestamp queries)"), rows);
        Assert.Contains(("", "opaque 6.50 ms"), rows);
        Assert.Contains(("GPU memory", "3.0 MiB (estimate)"), rows);
        Assert.Contains(rows, r => r.Item1 == "Pipelines");
        Assert.Equal(0, root.GetProperty("errors").GetInt32());
        Assert.Equal("Roughness", root.GetProperty("debugView").GetString());
        Assert.False(root.GetProperty("bloom").GetBoolean());
        Assert.True(root.GetProperty("fog").GetBoolean());
    }

    [Fact]
    public void WithoutASceneThereIsNoFogToggle()
    {
        using var document = JsonDocument.Parse(WorkerOverlay.Write(new WebGpuStats("webgpu", 0, 0, 0), [], [], new SceneLighting(), null));
        Assert.False(document.RootElement.TryGetProperty("fog", out _));
        Assert.Empty(document.RootElement.GetProperty("diagnostics").EnumerateArray());
    }
}
