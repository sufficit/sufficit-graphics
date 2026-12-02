# Renderer comparison, telemetry, debugging and improvement opportunities

First research: 2026-11-28 (renderer roadmap R1 to R7, kept below as history). Current comparison: **2026-11-30**,
against `main` at `6a242bb`. Every claim about our features was checked in `src/`. Claims about other projects come
from the linked primary sources; cells marked "?" could not be verified.

Scope (owner, 2026-11-29): a Blazor PBR visualisation component in C# for product viewers, configurators, digital
twins and 3D dashboards. It is not a game engine. Rain, water, wind and fog are frozen. There is one WebGPU renderer,
plus the native Dawn executor (`Sufficit.Graphics.WebGpu.Native`) for desktops and servers.

Related documents:

- [RESEARCH-SIMILAR-PROJECTS.md](RESEARCH-SIMILAR-PROJECTS.md): library-level landscape. Updated under M12, and owned
  by the [market evaluation](activities/202611301442-market-evaluation.md). Not edited here.
- [FIDELITY-RESULTS.md](FIDELITY-RESULTS.md): Render Fidelity scores.
- [PLAN-GRAPHICS.md](PLAN-GRAPHICS.md): the active plan. C15
  ([renderer roadmap and fidelity](activities/202611301301-renderer-roadmap-and-fidelity.md)) and C18
  ([telemetry](activities/202611301342-telemetry-configurator-viewer-gaps.md)) tracked the opportunities in this document.

## Where we stand (2026-11-30)

| Against | Summary |
|---|---|
| three.js r187 (WebGPURenderer, TSL) | Its feature surface and ecosystem are far wider (WebXR, SSR, TAA, node materials, a huge addon set). Our image is equivalent: our Render Fidelity mean is -17.61 dB, and its model-viewer front end scores -17.55. It has a better inspector: the Inspector addon includes Performance, Memory and Timeline tabs. It also has GPU timers (`GPUTimer` from r188). We are ahead on a C#-owned scene, a native executor, allocation budgets in CI and packet telemetry. |
| Babylon.js 9.38 | The most complete viewer engine: frame graph, Inspector v2 (extensible, 100k-node scenes), GPU picker, splats, WebXR, variants, and GPU and shader-compile counters. Its fidelity is level with ours (-17.50 dB). On telemetry and debugging tooling it is the reference we are furthest from. |
| PlayCanvas 2.24 | It leads on Gaussian splats, and MiniStats shows per-pass GPU timings on WebGPU plus an estimated VRAM budget. Its documentation covers PIX, RenderDoc and Xcode captures. It ships an editor product; we ship a component. |
| Filament 1.81 | It is native-first: wide KHR coverage, froxel lighting, and the best debug tooling of the group (matdbg live shader editing, fgviewer frame-graph viewer, cascade and froxel visualisation). Its web build is WebGL2, and its WebGPU backend is still maturing. Its fidelity is slightly closer (-18.24 dB). |
| Bevy 0.20 | It has per-pass CPU and GPU render diagnostics and Tracy integration. Per its documentation, GPU timestamps work only on Vulkan and DX12, not on WebGPU. It is a game engine in Rust and not a Blazor option. It is listed for its diagnostics design. |
| model-viewer 4.4 | It is the product-viewer benchmark: AR (WebXR, Scene Viewer, Quick Look), hotspots, variants, a poster and lazy loading, all with no code. It has no telemetry or debugging aids. For a viewer, the gap is its component-level product features, not rendering. |
| glTF Sample Renderer | The reference for KHR coverage, including extensions we lack (splats, interactivity; variants, diffuse transmission and gpu_instancing were added in C19 and C20). Its debug-channel list is the model for our debug views. It has no shadows. |
| .NET: Evergine 2026, WgpuSharp, KNI, Stride, Blazor wrappers | No .NET project ships a Blazor PBR component on WebGPU with diagnostics. Evergine has the most complete engine and a browser package, but it is a full engine with Studio on Windows, and no GPU profiler is documented. WgpuSharp is an alpha with an F3 stats overlay. KNI is WebGL only. Stride has no web target. The three.js and Babylon wrappers expose no telemetry in C#. Details: [RESEARCH-SIMILAR-PROJECTS.md](RESEARCH-SIMILAR-PROJECTS.md). |

Our distinctive assets:

- **Shared C#.** One C# scene, one frame packet, two executors (browser and Dawn).
- **Testability without a GPU.** `PacketReader`, `FrameBenchmarkTests` and `FrameAllocationTests` run with no GPU.
- **Visual and fidelity checks.** A visual-regression gate blocks the Pages deploy, and the Khronos Render Fidelity
  suite runs locally.

Our weakest area is runtime observability:

- No GPU timings.
- Errors go only to the browser console.
- No debug views, inspector or overlay component.
- No recovery from a lost device.

That weakness is the focus of the opportunities below.

## Feature matrix (2026-11-30)

| Capability | Ours (`6a242bb`) | three.js r187 | Babylon.js 9.38 | PlayCanvas 2.24 | Filament 1.81 | model-viewer 4.4 | glTF Sample Renderer |
|---|---|---|---|---|---|---|---|
| API surface | C# scene + `<WebGpuView>` | JS | JS | JS + editor | C++, Java, JS | HTML element | JS |
| Backend | WebGPU; Dawn native (Vulkan, D3D12, Metal) | WebGPU, WebGL2 fallback | WebGPU, WebGL2; Native | WebGPU, WebGL2 | GL, Vulkan, Metal; WebGL2 on the web; WebGPU in progress | WebGL2 (three.js r182) | WebGL2 |
| Metal-roughness PBR, multiple scattering | yes (Fdez-Agüera) | yes | yes | yes | yes | yes | yes |
| IBL from HDR, neutral studio default | yes (GPU GGX prefilter; diffuse from its roughness-1 mip since M9) | yes (PMREM) | yes | yes | yes | yes | yes |
| HDR target, tone mappers | yes: PBR Neutral, AgX, ACES | yes | yes | yes | yes | yes | Neutral, ACES, more |
| KHR material extensions | ior, specular, clearcoat, sheen, transmission, volume, iridescence, anisotropy, dispersion, diffuse_transmission, emissive_strength, unlit, pbrSpecularGlossiness | most | most | most | most, incl. diffuse_transmission | as three.js | all, incl. diffuse_transmission |
| `KHR_materials_variants` | yes (C19: read, write, `SelectVariant`, all variants resident) | addon | yes | ? | ? | yes | yes |
| `EXT_mesh_gpu_instancing` | yes (C20; also automatic instancing of equal draws) | yes | yes | ? | ? | as three.js | yes |
| Texture and mesh compression | KTX2/Basis (BC7, ASTC, ETC2), meshopt (EXT), Draco (pure C#), WebP | all | all | all | all | all | all |
| Other formats | OBJ; FBX and USD through Blender | many loaders | many | many | glTF | glTF | glTF |
| Shadows | 3–4 cascades with blending; spot and point shadows within budgets; masked and transmissive (coloured) casters | CSM addon, others | CSM, PCSS, more | CSM, clustered shadows | CSM, VSM, PCSS | soft ground shadow | none |
| Many lights | clustered forward, 16×9×24, up to 4,096 lights, built in C# | tiled (addon) | clustered | clustered | froxels | n/a | n/a |
| Post-processing | SSAO, 6-mip bloom, MSAA, specular AA, alpha-to-coverage; no TAA or SSR | GTAO, bloom, TAA, SSR, more | SSAO2, bloom, TAA, SSR, more | SSAO, bloom, TAA, more | SSAO, bloom, TAA, more | bloom/AA via three.js | none |
| Instancing, culling | automatic instancing; CPU frustum culling (camera and shadow); delta packets | manual instancing, `BatchedMesh` | thin instances, GPU picker | batching | yes | as three.js | n/a |
| Live scene edits | yes (`FrameBuilder.Sync`, incremental upload and release) | yes | yes | yes | yes | limited (scene graph API) | n/a |
| Picking | CPU ray cast (triangles, skinned pose), `OnPick` | CPU raycaster | CPU and GPU picker | yes | yes | hotspots, `positionAndNormalFromPoint` | yes (callbacks) |
| Skinning, morphs, clips | yes (GPU morphs) | yes | yes | yes | yes | yes | yes, plus `animation_pointer` |
| Gaussian splats | no | third party | yes | yes, leading | no | no | `KHR_gaussian_splatting` |
| Viewer features (AR, hotspots, poster) | hotspots (C19: `Scene.Annotations`, HTML overlay, facing and occlusion tests) | build your own | partial | partial | sample apps | **all** | n/a |
| Render Fidelity mean vs Cycles (dB, lower is closer) | **-17.61** (86) | -17.55 (84, model-viewer) | -17.50 (84) | not listed | -18.24 (85) | -17.55 (84) | -17.60 (85) |

Sources:

- three.js: [releases](https://github.com/mrdoob/three.js/releases), [WebGPU manual](https://threejs.org/manual/en/webgpurenderer).
- Babylon.js: [9.0 announcement](https://blogs.windows.com/windowsdeveloper/2026/03/26/announcing-babylon-js-9-0),
  [9.38.0](https://github.com/BabylonJS/Babylon.js/releases/tag/9.38.0),
  [Frame Graph v1.0](https://forum.babylonjs.com/t/frame-graph-v1-0-is-now-live/62163).
- PlayCanvas: [v2.24.3](https://github.com/playcanvas/engine/releases/tag/v2.24.3),
  [v2.19 splats](https://newreleases.io/project/github/playcanvas/engine/release/v2.19.0).
- Filament: [v1.81.0](https://github.com/google/filament/releases/tag/v1.81.0).
- model-viewer: [v4.3.0](https://github.com/google/model-viewer/releases/tag/v4.3.0),
  [v4.4.0](https://github.com/google/model-viewer/releases/tag/v4.4.0).
- glTF Sample Renderer: [README and extensions](https://github.com/KhronosGroup/glTF-Sample-Renderer).
- Bevy: [0.18](https://bevy.org/news/bevy-0-18/), [0.20](https://bevy.org/news/bevy-0-20/).
- Fidelity scores: [FIDELITY-RESULTS.md](FIDELITY-RESULTS.md); each renderer has its own exclusions.

Cells for other engines come from release notes and documentation. "addon" means a separate module from the same
project.

Our verified feature gaps for the visualiser scope, in order of value:

1. `KHR_materials_variants`, which is the core of a configurator (done in C19, 2026-11-30).
2. Hotspots and annotations (done in C19: `Scene.Annotations` and `<WebGpuView AnnotationTemplate>`).
3. `EXT_mesh_gpu_instancing` (done in C20: `Node.Instances`, batched without a node per instance).
4. `KHR_materials_diffuse_transmission` (done in C20).
5. TAA, for thin geometry in digital twins.

AR/WebXR and splats are outside the current scope. They are recorded, not proposed.

## Telemetry and profiling

| Capability | Ours | three.js | Babylon.js | PlayCanvas | Filament | Bevy |
|---|---|---|---|---|---|---|
| Frame-rate and frame-time readout | `WebGpuStats.Fps`, polled by `StatsAsync()`; the `<WebGpuDiagnostics>` overlay (C18) and the viewer's status line | Inspector Performance tab (r181+; stats-gl no longer works on WebGPU) | Inspector statistics, Performance Viewer | MiniStats overlay | `Renderer::getFrameInfoHistory()` | `FrameTimeDiagnosticsPlugin`, `LogDiagnosticsPlugin` |
| CPU split | `CSharpMs` (packet build) and `EncodeMs` (JS upload and encode), as moving averages | Inspector Timeline | `SceneInstrumentation`: frame, render, draw calls, active meshes, render targets | CPU timings in MiniStats | `FrameInfo` | CPU time per render pass (`RenderDiagnosticsPlugin`) |
| GPU time | **none** | `trackTimestamp` / `resolveTimestampsAsync`, replaced by `GPUTimer` in r188 (`dev`) | `EngineInstrumentation.gpuFrameTimeCounter` | **per pass** on WebGPU (`timestamp-query`); total only on WebGL2 | `gpuFrameDuration`, denoised | per pass on Vulkan and DX12; **not on WebGPU** |
| Shader compile time | none | ? | `shaderCompilationTimeCounter` | ? | ? | ? |
| Draws and instances | `Draws`, `Instances` (after culling) | `renderer.info` | yes | yes | yes | pipeline statistics |
| Upload and packet traffic | **`FrameBytes`, `UpdatedObjects`** (unique: a delta-packet measure) | n/a | n/a | n/a | n/a | n/a |
| GPU memory | `Resident`, `Released`, and since C18 `WebGpuStats.Memory` / `NativeRenderer.Memory`: estimated bytes per category, computed in C# | Inspector Memory tab (r185), `renderer.info.memory` | ? | VRAM estimate: textures, geometry, buffers | ? | `trace_tracy_memory` (CPU) |
| Frame capture | none; GPU objects and passes are unlabelled | browser tools; WebGPU Inspector extension | Spector.js (WebGL); WebGPU debug groups | guide for PIX, RenderDoc, Xcode, RGP, Nsight | `d.vulkan.renderdoc_capture`, debug-utils names | RenderDoc; Tracy GPU row |
| Errors to the application | since C18, `WebGpuDiagnostic` with stable codes through `WebGpuRenderer.Diagnostic`, `<WebGpuView OnDiagnostic>` and `NativeRenderer.Diagnostic` (WGSL messages, uncaptured errors, device loss, texture, frame and environment failures); `OnError` stays for start-up | overridable `onDeviceLost`, uncaptured-error handler | observables | ? | logs | panics converted to errors (0.20) |
| Device-lost recovery | none (logged) | flag set, the app decides | ? | ? | n/a | n/a |
| External tracing and metrics | none (no `Meter` or `ActivitySource`) | n/a | n/a | `TRACEID_RENDER_PASS` logs | systrace | Tracy, Chrome trace (Perfetto) |
| Benchmarks and budgets in CI | **`FrameBenchmarkTests`** (draws, quiet-frame resend, packet KiB), **`FrameAllocationTests`** (≤ 4 KiB per frame), `gpu-bench.mjs` (fps and C#/JS ms per scenario on a named adapter) | e2e screenshots | visualisation tests | ? | ? | ? |

Sources:

- three.js: [Inspector tabs](https://github.com/mrdoob/three.js/tree/dev/examples/jsm/inspector/tabs),
  [`GPUTimer`](https://github.com/mrdoob/three.js/blob/dev/src/renderers/common/GPUTimer.js),
  [`Renderer.js`, device loss](https://github.com/mrdoob/three.js/blob/dev/src/renderers/common/Renderer.js),
  [stats-gl and WebGPU](https://discourse.threejs.org/t/webgpu-r181-fyi-stats-gl-no-longer-compatible-with-webgpu/87944).
- Babylon.js: [instrumentation](https://doc.babylonjs.com/features/featuresDeepDive/scene/optimize_your_scene/),
  [Spector.js](https://github.com/BabylonJS/Spector.js).
- PlayCanvas: [MiniStats](https://developer.playcanvas.com/user-manual/optimization/mini-stats/),
  [GPU profiling](https://developer.playcanvas.com/user-manual/optimization/gpu-profiling/).
- Filament: [`Renderer.h`](https://github.com/google/filament/blob/main/filament/include/filament/Renderer.h),
  [`Engine.cpp` debug registry](https://github.com/google/filament/blob/main/filament/src/details/Engine.cpp).
- Bevy: [render diagnostics](https://docs.rs/crate/bevy_render/0.17.2/source/src/diagnostic/mod.rs),
  [profiling](https://docs.rs/crate/bevy/0.18.1/source/docs/profiling.md).
- .NET side: Stride's `GameProfiler` overlay and `Profiler.Begin(key)`
  ([doc](https://doc.stride3d.net/latest/en/manual/troubleshooting/profiling.html)). WgpuSharp has an F3 stats overlay
  ([repo](https://github.com/Oli-26/WGPUSharp)). Evergine documents no in-engine profiler.

## Debugging aids

| Aid | Ours | three.js | Babylon.js | PlayCanvas | Filament | glTF Sample Renderer |
|---|---|---|---|---|---|---|
| Material channel views (base colour, metallic, roughness, AO, emissive, extension channels) | `SceneLighting.DebugView` (C18): base colour, alpha, metallic, roughness, occlusion, emissive; no extension channels yet | none built in (community helper) | Inspector debug modes | ? | matdbg | **full list** (`GltfState.DebugOutput`) |
| Geometry views (normals, tangents, UV) | `DebugView`: shading and geometry normal, tangent, bitangent, UV0, UV1 | none built in | yes | ? | ? | yes |
| Wireframe, bounding boxes | none | per material, `BoxHelper` | yes, also with frame graphs | yes | ? | bounding volumes |
| Shadow cascades and light clusters | `DebugView.ShadowCascades`, `DebugView.LightClusters` (heat map) | ? | per-step frame-graph view | ? | `visualize_cascades`, `debug_froxel_visualization` | n/a |
| Overdraw | none | ? | ? | ? | ? | n/a |
| Scene inspector | none in the library; Ultima's model preview lists parts and materials | Inspector Viewer and Parameters tabs | Inspector v2: extensible, 100k+ nodes, texture inspector | editor | viewer GUI | UI |
| Render graph viewer | none (passes are fixed in the executors; see M4) | ? | NRGE, frame-graph steps with RTT capture | `TRACEID_RENDER_PASS_DETAIL` | fgviewer (live) | n/a |
| Shader hot reload or live edit | none (C# Hot Reload changes WGSL strings, but pipelines are built at start) | TSL rebuild | Node Material Editor | editor | **matdbg**: GLSL, MSL, SPIR-V and WGSL live edit | n/a |
| Validation | `WgslSourceTests` (reserved words, braces, `smoothstep` edges); WGSL compile messages logged; Dawn error scopes in native | browser | browser | browser | Vulkan validation layers | browser |
| Reference comparison | **visual-regression gate** (8 scenarios, blocks deploy); **Render Fidelity** tooling (`render.mjs`, `render-all.mjs`, `score.mjs`); native `render --compare`; `gpu-capture.mjs` | e2e screenshots | visualisation tests | ? | renderdiff | is the reference |
| Command-stream inspection | **`PacketReader`** (tests) decodes every section; `window.__sufficitGraphicsWebGpu` hook | n/a | n/a | n/a | n/a | n/a |
| Cost ablation | viewer query options: `shadows=0`, `ao=`, `bloom=`, `msaa=1`, `cascades=`, `pshadows=`, `sshadows=`, `tshadows=0` | manual | Inspector toggles | ? | viewer GUI | n/a |
| Asset check | `sufficit-graphics inspect` (round trip of glTF, Draco, OBJ, FBX, USD) | n/a | sandbox | editor | `gltf_viewer` | Khronos validator |

Sources:

- Babylon.js: [Inspector v2](https://doc.babylonjs.com/toolsAndResources/inspectorv2),
  [extensibility](https://doc.babylonjs.com/toolsAndResources/inspectorv2/extensibilityAPI).
- Filament: [matdbg](https://google.github.io/filament/dup/matdbg.html),
  [fgviewer](https://google.github.io/filament/dup/fgviewer.html),
  [viewer GUI](https://github.com/google/filament/blob/main/libs/viewer/src/ViewerGui.cpp).
- glTF Sample Renderer: [debug outputs](https://github.com/KhronosGroup/glTF-Sample-Renderer/blob/main/source/GltfState/gltf_state.js).
- three.js: [community debug views](https://dev.to/tonyblu331/i-missed-engine-debug-views-in-threejs-so-i-built-a-webgpu-helper-3o32).
- [WebGPU Inspector](https://addons.mozilla.org/firefox/addon/webgpu-inspector).

Spector.js captures WebGL only, so it is not an option for us. In the browser, captures go through the WebGPU
Inspector extension or through RenderDoc/PIX on Chrome's GPU process. Natively, RenderDoc and PIX attach to Dawn.

## Improvement opportunities

All of these keep "C# decides, JS executes":

- C# names passes, chooses what to measure, formats messages and owns resource sizes.
- The executors only time, label and report raw facts.
- Every change to the JS executor is mirrored in `NativeExecutor*.cs`.
- Steady frames still allocate nothing.

Items that the [market evaluation](activities/202611301442-market-evaluation.md) already holds are referenced, not repeated:

- M4: passes as data, the prerequisite for a frame-graph viewer.
- M9: DamagedHelmet gap and Render Fidelity registration.
- M13: splitting `FrameBuilder`.

Impact and cost: H/M/L for impact; S is up to a day, M a few days, L more.

| # | Opportunity | Impact | Cost | Depends on |
|---|---|---|---|---|
| T1 | Structured diagnostics (`OnDiagnostic` with codes) | H | S | none |
| T2 | Device-lost recovery | H | M | T1 |
| T3 | GPU timestamp queries per pass in `WebGpuStats` | H | M | none |
| T4 | `SceneLighting.DebugView` (material, geometry, shadow, cluster views) | H | S–M | none |
| T5 | GPU memory accounting in bytes | M | S | none |
| T6 | `<WebGpuDiagnostics>` overlay component | M | S | T3, T4, T5 help |
| T7 | .NET `Meter` and `ActivitySource` (OpenTelemetry) | M | S | T1, T3 |
| T8 | Debug labels, debug groups and capture hooks (RenderDoc, PIX, WebGPU Inspector) | M | S (labels), M (RenderDoc API) | none |
| T9 | Frame capture and replay (`.sgcap`: packets plus uploads) | M | M | T8 |
| T10 | `<SceneInspector>` component | M | M | T4 |
| T11 | WGSL hot reload in development | L–M | M | none |
| T12 | Load-time asset diagnostics (unsupported or required extensions, missing data) | M | S | T1 |
| T13 | Overdraw and wireframe views | L | M | T4 |

### T1. Structured diagnostics

Problem: an application cannot see WGSL errors, device loss, texture failures or frame exceptions. They reach only
the console. `OnError` (a string) fires only when start-up fails.

Design:

- **The record.** A `WebGpuDiagnostic` record carries `Code`, `Severity`, `Source`, `Message`, optional `Detail` and
  `ResourceId`. `Code` is an enum: `ShaderCompilation`, `Validation`, `OutOfMemory`, `DeviceLost`,
  `TextureCreateFailed`, `Ktx2Unavailable`, `FrameFailed`, `SyncFramesUnavailable`, `UnsupportedExtension`, and so on.
  `Source` is `Browser` or `Native`.
- **Browser.** The executor forwards raw facts through one `callbacks.invokeMethodAsync("OnDiagnostic", code,
  args...)`. Its sources are the `getCompilationInfo` messages, `device.onuncapturederror`, `device.lost`, the
  texture catch and the frame catch. C# builds the message text.
- **De-duplication.** Repeats are suppressed in C# by (code, resource), with a counter, so a broken shader does not
  flood interop every frame.
- **Surfaces.** `WebGpuRenderer.Diagnostic` (an event) and `<WebGpuView OnDiagnostic>`. `OnError` stays for
  compatibility and receives errors only.
- **Native.** `NativeRenderer.Messages` becomes `Diagnostics`. Error scopes and the device-lost callback map to the
  same codes, and `Messages` stays as a projection.

Tests: a fake JS callback drives every code. The native GPU tests assert one `Validation` diagnostic for a
deliberately invalid pipeline.

### T2. Device-lost recovery

Problem: a lost device (driver reset, tab in the background on mobile, GPU process crash) leaves a dead canvas. We
have an advantage here: C# already holds everything needed to rebuild. `GpuResources` has meshes, materials,
textures and pipelines; the environment is in `SceneLighting`; the packet is self-describing.

Design:

- **Detection.** On `lost` with a reason other than `destroyed`, the executor reports `DeviceLost`.
- **Rebuild.** C# calls `create` again on the same canvas, resets the upload cursors and the uploaded environment,
  re-uploads, and sends a `full` packet.
- **Retries.** At most three, with back-off. Then `<WebGpuView>` shows the `Unavailable` panel with the `Failed`
  reason.
- **Events.** `DeviceLost` and `DeviceRestored` diagnostics are raised.
- **Native.** `NativeRenderer` recreates the device the same way for long-running servers.

Tests:

- **Browser.** Call `device.destroy()` through the `window.__sufficitGraphicsWebGpu` hook in headless Chrome. This
  gives the reason `destroyed`, so the test needs a flag that forces the recovery path. Alternatively, use
  `chrome://gpucrash`.
- **Native.** Force a loss with the destroy path of `NativeRenderer`.

### T3. GPU timestamp queries per pass

No other WebGPU viewer in .NET has this. PlayCanvas is the web reference.

Design:

- **Option.** `WebGpuViewOptions.GpuTiming` (default off; on in the viewer). At creation the executor adds
  `timestamp-query` to `requiredFeatures` when the adapter has it. It already does the same for compressed formats.
- **Packet.** C# writes a header word with the timing flag and the number of timed passes. Following the packet
  rule, this updates `FrameBuilder.Build` documentation, `PacketReader` and `PacketLayout`. C# also owns the pass
  table, `RenderPassKind`: shadow cascade, spot, point face, tint, mirror, opaque, transmission copy, water, bloom
  and output.
- **Executor.** It adds `timestampWrites` to each pass it encodes, in packet order. It resolves into a ring of three
  mappable buffers and maps asynchronously, so it never stalls. It reports raw tick pairs, a few frames late, as
  PlayCanvas does.
- **Stats.** C# converts ticks to milliseconds and aggregates by kind. `WebGpuStats` gains `GpuMs` and
  `IReadOnlyList<PassTiming> Passes`, where `PassTiming` is (Kind, Count, Ms).
- **Native.** Dawn has the same feature, so `NativeRenderer.LastFrameTimings` mirrors it. This needs a check that
  WebGPUSharp exposes `QuerySet`.
- **Benchmark.** `gpu-bench.mjs` prints the per-pass columns. That would have answered "the night scene is the fog"
  directly, without the one-option-at-a-time ablation of 2026-11-29.

Caveats: Chrome quantises timestamps to 100 µs unless `--enable-webgpu-developer-features` is set. Some adapters lack
the feature; there `GpuMs` is null, not 0.

### T4. Debug views

Design:

- **The option.** `SceneLighting.DebugView`, an enum:
  - Material: `None`, `BaseColor`, `Metallic`, `Roughness`, `Occlusion`, `Emissive`, `Alpha`, `Transmission`,
    `ClearCoat`, `Sheen`.
  - Geometry: `ShadingNormal`, `GeometryNormal`, `Tangent`, `Uv0`, `Uv1`.
  - Lighting: `DirectOnly`, `IblOnly`, `ShadowCascades`, `ShadowVisibility`, `LightClusters`.
- **Shader.** One globals word, through `GlobalsLayout`, so no layout constant is written by hand. The surface shader
  switches after material evaluation and writes the channel. The output pass reads the same word and skips tone
  mapping, bloom and SSAO, so values are linear and comparable.
- **Lighting views.** `ShadowCascades` tints by the cascade index that `shadow()` picked. `LightClusters` maps the
  cluster's light count to a heat ramp from the existing cluster buffer.
- **No executor change.** Both executors get it for free: same WGSL, same globals. A uniform switch costs nothing
  when it is `None`; if measurement says otherwise, use a pipeline override constant chosen by C#.
- **Channel names.** They follow the glTF Sample Renderer's `DebugOutput`, so the same model can be compared channel
  by channel against the reference implementation. This also speeds up M9.
- **Viewer.** A `debug=` query option.
- **Tests.** One visual scenario per family, plus a `WgslSourceTests` entry.

### T5. GPU memory accounting

C# already knows every size, so no JS is needed:

- vertex and index bytes per mesh;
- texture width × height × format block size × mip chain, with KTX2 transcoded size taken from the chosen format;
- environment cube and irradiance;
- shadow arrays, from `SceneLighting` sizes and layer capacities;
- render targets, from canvas size, sample count and `rgba16float`;
- bloom mips, the opaque copy and tint layers.

`WebGpuStats.Memory` reports bytes per category, next to `Resident` and `Released`. A `MemoryBudget` option raises a
`MemoryBudgetExceeded` diagnostic (T1). The figure is an estimate, as PlayCanvas labels its own; drivers pad.

### T6. `<WebGpuDiagnostics>` overlay component

It is a pure Blazor component in `Sufficit.Graphics.WebGpu`, with no JavaScript:

- **Input.** `<WebGpuDiagnostics Renderer="r" />` polls `StatsAsync` at 1 Hz, or listens to a stats event.
- **Readout.** Adapter, fps and frame-time sparkline, C# and JS ms, GPU ms per pass (T3), draws and instances,
  packet KiB, updated objects, memory per category (T5), and the last diagnostics (T1).
- **Controls.** A debug-view selector (T4) and toggles for the existing `SceneLighting` cost switches: shadows, SSAO,
  bloom, cascades and shadow budgets.
- **Collapsed.** One line, like the viewer's current status line, which the overlay replaces.

It is MiniStats and the three.js Inspector in Blazor. The viewer (`?stats=1`) and Ultima's preview use it.

### T7. .NET metrics and traces

- **Meter.** `Meter("Sufficit.Graphics")` with:
  - histograms `graphics.frame.build` (C# ms) and `graphics.frame.gpu` (T3);
  - counters `graphics.packet.bytes`, `graphics.uploads.bytes` and `graphics.diagnostics` (tag: code);
  - observable gauges for resident bytes (T5) and draws.
- **Activities.** `ActivitySource("Sufficit.Graphics")` spans for `LoadAsync`, uploads, environment preparation and
  prefilter, KTX2 transcode, Draco and meshopt decode, and `NativeRenderer.Render`.
- **Cost.** Instruments are static, and recording is skipped when nobody listens (`Enabled`). There are no tags on
  per-frame instruments, so steady frames still allocate nothing (`FrameAllocationTests` guards this).
- **Value.** It works on Blazor Server and in native thumbnail or server rendering, where OpenTelemetry or
  `dotnet-counters` collect it with no browser at all. No JS engine can offer this to a .NET team.

### T8. Labels, debug groups and capture hooks

- **Labels.** C# sends labels with each create call: the mesh, material and texture name, otherwise the id, and the
  pass kind. The executor sets `label` and wraps each pass in `pushDebugGroup` / `popDebugGroup`. This is on by
  default in Debug builds and opt-in in Release (`WebGpuViewOptions.Labels`), because strings cost interop at load
  time only.
- **Effect.** Validation messages (T1) name the object. RenderDoc, PIX, Xcode and WebGPU Inspector captures show our
  pass names.
- **Native capture.** `NativeRenderer.CaptureNextFrame(path)` uses the RenderDoc in-app API when RenderDoc is loaded,
  and `sufficit-graphics render --capture` exposes it.
- **Documentation.** Document the browser path in the skill: the WebGPU Inspector extension, and Chrome with
  `--disable-gpu-sandbox` under RenderDoc.

### T9. Frame capture and replay

This is unique to our architecture: everything a frame needs is the uploads plus the packet.

- **Recording.** A recorder in `WebGpuRenderer` writes the create calls since load (mesh, material, texture,
  pipeline, environment, release) and N packets to a `.sgcap` file. It is triggered from the overlay (T6) or by API.
- **Replay.** `NativeRenderer.Replay(capture)` and `sufficit-graphics replay x.sgcap out.png` replay it headless.
- **Use.** A user's broken frame becomes a reproducible test on lavapipe in CI, without their scene or their
  application.

### T10. `<SceneInspector>` component

- **Tree.** Nodes with visibility and transform; meshes and primitives with triangles and attributes; materials with
  live-editable factors and texture slots, which the live scene already picks up through `Sync` and material
  comparison; lights; animation clips.
- **Selection.** Selecting through `OnPick` highlights the part with an emissive `Material.Clone()`, the pattern
  Ultima's model preview proved.
- **Origin.** Promote that preview's generic parts into the library. It pairs with T4 and T6.

### T11. WGSL hot reload in development

- **Reload.** `WebGpuRenderer.ReloadShadersAsync()` rebuilds the modules and re-sends `createPipeline` for every
  pipeline id. C# owns the WGSL, so `dotnet watch` Hot Reload of `WgslShaders*.cs` plus this call closes the loop.
- **Override.** A dev-only `WgslShaders` override directory serves the native renderer, the CLI and the viewer
  (`?shaders=`).
- **Errors.** Compile errors arrive as T1 diagnostics with line and column.
- **Reference.** Filament's matdbg; the full editor UI is out of scope.

### T12. Load-time asset diagnostics

The glTF reader reports these as diagnostics:

- `extensionsUsed` entries that we ignore (we have the `GltfExtensions.Supported` set);
- `extensionsRequired` entries that we fail on;
- missing tangents (derived), oversized textures for the device, and KTX2 without the transcoder package.

`sufficit-graphics inspect` prints the same list. This makes "why does my model look different" self-service.

### T13. Overdraw and wireframe

- **Overdraw.** An additive-count pipeline variant, chosen by C# as a pipeline key, into an `r32float` target; the
  output pass reads it as a heat ramp.
- **Wireframe.** WebGPU has no polygon mode. C# derives a line-list index buffer per mesh on demand and draws it
  with a flat pipeline, or a barycentric shader uses a non-indexed copy.
- **Priority.** Both need executor work in two places, so they come after T4.

### Suggested order

1. T1, T4 and T5: cheap, all in C#, immediate value.
2. T3 and T6: measurement visible in the component.
3. T2: robustness for production dashboards.
4. T7, T8 and T12.
5. T9, T10 and T11 as consumers ask.

Status 2026-11-30: T1 to T13 are delivered (checkpoint C18,
[telemetry](activities/202611301342-telemetry-configurator-viewer-gaps.md)). Wireframe uses the barycentric option
(meshes uploaded without shared vertices while the view is on); overdraw counts in the HDR target rather than a separate
`r32float` one; hot reload recreates the executor on the same device instead of re-sending only the pipelines.

Outside telemetry, the feature gap with the most product value was `KHR_materials_variants` for configurators; C19
added it with annotations (hotspots) on 2026-11-30.

## History: roadmap of 2026-11-28 (R1 to R7)

Status on 2026-11-30, checked in code. The original text follows, unchanged except for the status lines.

| Item | Status | Where |
|---|---|---|
| R1 IBL and neutral environment | **done** | C15a: `EnvironmentMap`, SH9, GGX prefilter, BRDF LUT, multiple scattering |
| R2 HDR pipeline and output transform | **done** | C15a: `rgba16float`, PBR Neutral, AgX, ACES, exact sRGB |
| R3 KHR material extensions | **done** (variants in C19; diffuse transmission and gpu_instancing in C20) | C15d, C15e, C19, C20 |
| R4 image quality | **done except TAA** (FXAA dropped) | C15h |
| R5 shadows for large worlds | **done** | C15f, C15g, C15k, C15l |
| R6 throughput | **done**: instancing, culling, delta packets, clustered lighting, KTX2, meshopt, Draco. Render bundles and GPU culling deferred on measurements | C15b, C15c, C15k, C17, M10 |
| R7 fidelity as a test | **done** locally and in CI; registration pending | C15i, C15j; M9 |

Results on 2026-11-28, after R1 and R2. MetalRoughSpheres went from black metals to -12.51 dB (Babylon.js -11.85,
model-viewer -12.50, Sample Viewer -12.56). DamagedHelmet scored -10.69 (others -13.68 to -14.50). The current full
suite is in [FIDELITY-RESULTS.md](FIDELITY-RESULTS.md).

### R1. Image-based lighting and a neutral default environment

Status: done (C15a).

- Load an equirectangular HDR (Radiance RGBE, decoded in C#) or a KTX2 cubemap.
- Prefilter on the GPU with WGSL compute owned by C#: a GGX importance-sampled specular cubemap with roughness across
  mips, diffuse irradiance as 9 spherical-harmonic coefficients computed in C#, and a split-sum BRDF LUT
  ([LearnOpenGL](https://learnopengl.com/PBR/IBL/Specular-IBL), [Bruop IBL](https://bruop.github.io/ibl)).
- Multiple-scattering energy compensation
  ([Fdez-Agüera 2019](https://www.jcgt.org/published/0008/01/03/paper.pdf);
  [VTK 9.6](https://docs.vtk.org/en/latest/release_details/9.6/multiscatter-ibl.html)).
- A procedural neutral studio as the default, like model-viewer's neutral lighting.

### R2. HDR pipeline and a correct output transform

Status: done (C15a).

- Render into `rgba16float`, then a full-screen output pass: exposure, tone mapping (PBR Neutral, AgX, ACES) and the
  exact sRGB OETF.
- Blending in linear light; enables bloom and the fidelity comparisons.

### R3. Material coverage (KHR extensions)

Status: done (C15d, C15e; `KHR_materials_variants` in C19; `KHR_materials_diffuse_transmission` and
`EXT_mesh_gpu_instancing` in C20).

Planned order: specular and ior, clearcoat, transmission and volume, sheen, emissive_strength, then iridescence,
anisotropy and dispersion. Also `KHR_texture_transform` and `texCoord` on every slot, and the `TANGENT` attribute.

### R4. Image quality

Status: done except TAA (C15h).

Geometric specular anti-aliasing
([JCGT 2021](https://www.jcgt.org/published/0010/02/02/paper-lowres.pdf)), alpha-to-coverage, SSAO and bloom. FXAA was
dropped, because MSAA plus specular anti-aliasing cover it.

### R5. Shadows for large worlds

Status: done (C15f, C15g, C15k, C15l).

Cascades, spot and point shadows, alpha-tested casters, and reverse-Z with `depth32float`. PCSS was not done.

### R6. Throughput

Status: done, except render bundles and GPU culling, which wait for a measurement.

- Instancing ([three.js PR](https://www.github.com/mrdoob/three.js/pull/28347)).
- Frustum culling in C#, then GPU culling ([Toji, indirect draws](https://toji.dev/webgpu-best-practices/indirect-draws)).
- Render bundles ([Toji](https://toji.dev/webgpu-best-practices/render-bundles)).
- Delta packets and clustered forward lighting.
- KTX2 and meshopt; Draco was added in C17.

### R7. Fidelity as a test

Status: CI goldens and the full local suite done (C15i, C15j). Registration in the Render Fidelity generator is
submitted
([generator PR #6](https://github.com/KhronosGroup/glTF-Render-Fidelity-Generator/pull/6)) and tracked under M9.
