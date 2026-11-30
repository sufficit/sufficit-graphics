// Purpose: example of telemetry and debugging with Sufficit.Graphics' native renderer: OpenTelemetry metrics and traces
//          from the "Sufficit.Graphics" Meter and ActivitySource, per-pass GPU time, GPU memory, structured diagnostics,
//          a debug view and a frame capture (.sgcap) replayed headlessly.
// Usage: dotnet run --project samples/Sufficit.Graphics.Telemetry [-- model.glb]
//        Linux needs libc++1 and libunwind (see tests/README.md); without a GPU the example exits with the reason.
// Last modified: 2026-11-30
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using Sufficit.Graphics;
using Sufficit.Graphics.Formats.Gltf;
using Sufficit.Graphics.Formats.Gltf.Draco;
using Sufficit.Graphics.Viewer;
using Sufficit.Graphics.WebGpu;
using Sufficit.Graphics.WebGpu.Native;

// 1. OpenTelemetry: one name covers every package (frame build and GPU time, packet and upload bytes, diagnostics by code,
//    resident memory, draws, instances; traces for load, upload, environment, render, glTF, Draco, meshopt, KTX2).
using var tracing = Sdk.CreateTracerProviderBuilder().AddSource(GraphicsTelemetry.Name).AddConsoleExporter().Build();
using var metrics = Sdk.CreateMeterProviderBuilder().AddMeter(GraphicsTelemetry.Name).AddConsoleExporter().Build();

// 2. Renderer with GPU timing, a memory budget and labelled GPU objects.
var options = new NativeRendererOptions { GpuTiming = true, MemoryBudget = 256L << 20, Labels = true };
if (!NativeRenderer.TryCreate(out var created, out var reason, options))
{
    Console.WriteLine($"No WebGPU adapter: {reason}");
    return 1;
}
using var renderer = created!;
Console.WriteLine($"Adapter: {renderer.Adapter}");

// 3. Structured diagnostics: stable codes, severity and source; repeats are coalesced into Count.
renderer.Diagnostic += d => Console.WriteLine($"[{d.Severity}] {d.Source}/{d.Code}: {d.Message}{(d.Count > 1 ? $" (x{d.Count})" : "")}");

var scene = args.Length > 0 ? GltfReader.Load(args[0], new GltfReadOptions().UseDraco()) : ForestDemo.Create(60);
renderer.Load(scene);

// 4. Render a few frames: timestamps are read back without stalling, so per-pass times appear after a frame or two.
RenderedImage image = null!;
for (var frame = 0; frame < 5; frame++) image = renderer.Render(640, 440, frame / 60.0);
image.SavePng("telemetry-example.png");

Console.WriteLine($"GPU time: {renderer.GpuMs?.ToString("0.00") ?? "n/a (no timestamp-query on this adapter)"} ms");
foreach (var pass in renderer.Passes) Console.WriteLine($"  {pass.Kind} x{pass.Count}: {pass.Ms:0.00} ms");
var m = renderer.Memory;
Console.WriteLine($"GPU memory: textures {Mib(m.Textures)}, meshes {Mib(m.Meshes)}, buffers {Mib(m.Buffers)}, targets {Mib(m.RenderTargets)}, shadows {Mib(m.ShadowMaps)}, environment {Mib(m.Environment)} MiB");

// 5. Debug view: same WGSL as the browser, so the image matches what <WebGpuDiagnostics> shows in a page.
renderer.Lighting.DebugView = DebugView.ShadowCascades;
renderer.Render(640, 440).SavePng("telemetry-example-cascades.png");
renderer.Lighting.DebugView = DebugView.None;

// 6. Frame capture: record uploads and packets, then replay them headlessly (the same file a browser can download).
// The capture completes during the next Render calls, so start it, render, then await it.
var pending = renderer.CaptureAsync(3);
for (var frame = 0; frame < 3; frame++) renderer.Render(640, 440);
var capture = await pending;
capture.Save("telemetry-example.sgcap");
renderer.Replay(capture).SavePng("telemetry-example-replay.png");
Console.WriteLine($"Capture: {capture.Frames} frames; images and telemetry-example.sgcap written to {Environment.CurrentDirectory}");

// Flush the exporters before exiting.
metrics.ForceFlush();
return 0;

static string Mib(long bytes) => (bytes / 1048576.0).ToString("0.0");
