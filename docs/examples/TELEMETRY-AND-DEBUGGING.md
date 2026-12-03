# Example: telemetry and debugging

Two runnable examples. Both compile against the current API and were run on 2026-11-30: the browser page in headless
Chrome (SwiftShader WebGPU) and the console on an AMD RDNA 2 GPU (RADV).

| Example | Where | Shows |
|---|---|---|
| Blazor page | [`samples/Sufficit.Graphics.Viewer/Pages/TelemetryExample.razor`](../../samples/Sufficit.Graphics.Viewer/Pages/TelemetryExample.razor), route `/example/telemetry` (`?model=<url>.glb` optional) | `OnDiagnostic`, `<WebGpuDiagnostics>`, `<SceneInspector>`, `StatsAsync` polling, `SceneLighting.DebugView`, view options |
| Native console | [`samples/Sufficit.Graphics.Telemetry`](../../samples/Sufficit.Graphics.Telemetry/Program.cs) | OpenTelemetry metrics and traces, per-pass GPU time, GPU memory, diagnostics, a debug view, `.sgcap` capture and replay |

## Blazor page

```razor
<WebGpuView Scene="_scene" Options="_options" OnReady="Ready" OnDiagnostic="Diagnosed" OnUnavailable="a => _unavailable = a.Message" />
@if (_renderer is not null)
{
    <WebGpuDiagnostics Renderer="_renderer" Expanded="true" ShowControls="true" />
    <SceneInspector Renderer="_renderer" Highlight="true" OnSelect="n => _selected = n?.Name" />
}

@code {
    // GpuTiming: per-pass GPU time when the adapter has timestamp queries. MemoryBudget: one MemoryBudgetExceeded
    // diagnostic per crossing. Labels: named GPU objects for browser or RenderDoc captures.
    private readonly WebGpuViewOptions _options = new() { GpuTiming = true, MemoryBudget = 256L << 20, Labels = true };

    // StatsAsync is a JS round trip: poll about once a second, never per frame.
    private async Task PollAsync(PeriodicTimer timer)
    {
        while (await timer.WaitForNextTickAsync() && _renderer is { } renderer)
        {
            _stats = await renderer.StatsAsync(); // Fps, Draws, Instances, FrameBytes, CSharpMs, EncodeMs, GpuMs, Passes, Memory
            await InvokeAsync(StateHasChanged);
        }
    }

    private void Diagnosed(WebGpuDiagnostic d) => _diagnostics.Insert(0, d); // Code, Severity, Source, Message, Count

    private void ShowNormals() => _renderer!.Lighting.DebugView = DebugView.ShadingNormal;
}
```

- `<WebGpuDiagnostics>` and `<SceneInspector>` are overlays (top left and top right of the view's container, which
  needs `position: relative`); pass `Style` to move them. Neither costs anything when it is not on the page.
- The overlay's cost toggles (shadows, SSAO, bloom, fog) and per-pass GPU time answer "what is this frame spending
  on"; its **Download .sgcap** button records frames that `sufficit-graphics replay file.sgcap out.png` reproduces
  without the app.
- Load-time notes (ignored extensions, derived tangents) arrive through the same `OnDiagnostic` as `AssetInfo` or
  `UnsupportedExtension`.

## Applied render scale

Subscribe on an existing view to update an overlay when a submitted frame changes resolution.

```razor
<WebGpuView Scene="_scene" OnRenderScaleChanged="ScaleChanged" />
<p>@resolution</p>

@code {
    private string resolution = "Waiting for the first frame";

    private void ScaleChanged(RenderScaleChangedEventArgs change)
    {
        resolution = $"Scene {change.SceneWidth}×{change.SceneHeight}, output {change.CanvasWidth}×{change.CanvasHeight}";
    }
}
```

Scene dimensions describe the color target before upscaling. Canvas dimensions are the final output in
physical pixels. `PixelRatio` is the effective canvas density after quality limits and dynamic scaling.
The first notification has reason `Initial`. A host size or density change that affects the reported state
produces `Resize`. An adjustment by the resolution controller produces `DynamicResolution`.
Identical dimensions and density produce no further notifications.

Browser and native renderers expose `RenderScaleChanged` and a nullable `AppliedRenderScale` snapshot.
Late subscribers immediately receive the current dimensions with reason `Initial`. In a rendering worker,
subscribe inside the worker's .NET runtime and forward events if the page needs them. The worker host
supplies its CSS dimensions and device pixel ratio on resize. Native surfaces use a pixel ratio of one.

## Native console with OpenTelemetry

```csharp
using var tracing = Sdk.CreateTracerProviderBuilder().AddSource(GraphicsTelemetry.Name).AddConsoleExporter().Build();
using var metrics = Sdk.CreateMeterProviderBuilder().AddMeter(GraphicsTelemetry.Name).AddConsoleExporter().Build();

var options = new NativeRendererOptions { GpuTiming = true, MemoryBudget = 256L << 20, Labels = true };
if (!NativeRenderer.TryCreate(out var created, out var reason, options)) { Console.WriteLine(reason); return 1; }
using var renderer = created!;
renderer.Diagnostic += d => Console.WriteLine($"[{d.Severity}] {d.Source}/{d.Code}: {d.Message}");

renderer.Load(GltfReader.Load(path, new GltfReadOptions().UseDraco()));
for (var frame = 0; frame < 5; frame++) renderer.Render(640, 440, frame / 60.0); // timestamps arrive a frame or two later
foreach (var pass in renderer.Passes) Console.WriteLine($"{pass.Kind} x{pass.Count}: {pass.Ms:0.00} ms");
Console.WriteLine(renderer.Memory); // bytes per category

renderer.Lighting.DebugView = DebugView.ShadowCascades;
renderer.Render(640, 440).SavePng("cascades.png");

var pending = renderer.CaptureAsync(3);                    // completes during the next Render calls
for (var frame = 0; frame < 3; frame++) renderer.Render(640, 440);
var capture = await pending;
capture.Save("frames.sgcap");
renderer.Replay(capture).SavePng("replay.png");            // byte-identical to the live frame
```

Output on the AMD RDNA 2 integrated GPU (forest, 640x440):

```
GPU time: 4.00 ms
  CascadeShadow x3: 0.59 ms
  Opaque x1: 2.03 ms
  Bloom x11: 0.13 ms
  Output x1: 1.25 ms
GPU memory: textures 0.0, meshes 0.1, buffers 0.0, targets 19.4, shadows 32.0, environment 4.0 MiB
```

The exporters print the `graphics.*` instruments (`graphics.frame.build`, `graphics.frame.gpu`, `graphics.packet.bytes`,
`graphics.uploads.bytes`, `graphics.diagnostics`, `graphics.memory.resident`, `graphics.draws`, `graphics.instances`)
and the activities (`graphics.load`, `graphics.upload`, `graphics.environment.prepare`, `graphics.render`,
`graphics.replay`, plus glTF, Draco, meshopt and KTX2 decoding). Swap the console exporters for OTLP to send them to a
collector; steady frames allocate nothing with a listener attached.

Run it with `dotnet run --project samples/Sufficit.Graphics.Telemetry [-- model.glb]`; on Linux the native renderer
needs `libc++1` and `libunwind` (see [tests/README.md](../../tests/README.md)).
