# Worker hosting

Objective: let the WebGPU renderer run in a dedicated worker on an `OffscreenCanvas`, driven by a .NET runtime that
is not Blazor, while the current Blazor path keeps working unchanged. A visualiser gains a UI thread free of frame
work; Ultima needs it to draw the game in its rendering worker (decided by the maintainer on 2026-11-30, see
[Ultima's renderer plan](https://github.com/sufficit/sufficit-game-ultima/blob/main/docs/PLAN-GRAPHICS-RENDERER.md)).

## Today

- `WebGpuRenderer.CreateAsync(IJSRuntime, ElementReference, …)` imports the executor module through `IJSRuntime`,
  creates it on a DOM canvas and keeps an `IJSObjectReference` handle.
- C# calls the executor by name through that handle: `createTexture`, `createMaterial`, `createMesh`,
  `createPipeline`, `createMorph`, `createEnvironment`, `clearEnvironment`, `clear`, `release`, `stats`, `timings`,
  `maxTextureDimension`, `recover`, `reloadShaders`, `dispose` (19 call sites).
- The executor calls C# back through a `DotNetObjectReference` (`invokeMethodAsync`): `OnFrame`, `OnDrag`, `OnClick`,
  `OnWheel`, `OnDiagnostic`, `OnAnnotations`. The synchronous frame path already uses `[JSExport]` (`FrameExports`).
- DOM dependencies in the executor: pointer and wheel listeners on the canvas, `getBoundingClientRect`,
  `clientWidth`/`clientHeight` and `window.devicePixelRatio` for the size, `window.__sufficitGraphicsWebGpu` as a
  diagnostics hook, and `document` only in `download`.

## Checkpoints

1. Done. Executor channel in C#: `ExecutorChannel` owns every call from C# to the executor (15 methods, typed with
   the arguments the executor takes), and `BlazorExecutorChannel` implements it over the `IJSObjectReference` module
   and handle. `WebGpuRenderer` no longer holds JS references. Callbacks from the executor still go through the
   `DotNetObjectReference` of `Callbacks`; the worker transport replaces them in checkpoint 3. Tests: 866 passed,
   107 skipped (native GPU tests), 0 failed; the visual regression runs in the Pages workflow on push.
2. Done. Host-neutral executor: pointer and wheel handling moved into executor methods (`pointerDown`,
   `pointerMove`, `pointerUp`, `pointerCancel`, `wheel`, in CSS pixels relative to the canvas); a DOM canvas feeds
   them from its listeners, and any other canvas (an `OffscreenCanvas`) gets no listeners. The api returned by
   `create()` exposes those methods and `resize(width, height, ratio)`, which replaces `clientWidth`,
   `clientHeight` and `devicePixelRatio` for a host without layout and survives device recovery and shader reload.
   The diagnostics hook is `globalThis.__sufficitGraphicsWebGpu`. Annotations still need a DOM overlay and stay
   unavailable to a worker host. Evidence: the visual regression on a local viewer publish passed all 12 scenarios
   with zero difference; the worker path itself is exercised from checkpoint 3.
3. Done. JSImport/JSExport transport for a plain .NET WebAssembly runtime (no Blazor), created from a `JSObject`
   canvas inside a worker; callbacks through `[JSExport]` entry points keyed by renderer id. In the code:
   `WebGpuRenderer.CreateAsync(JSObject canvas, hostModuleUrl, options, onFrame)` imports
   `sufficit-graphics-webgpu-host.js`, which builds the executor with a callbacks shim over `WorkerExports`
   (`Frame` and `AsyncPacket` for the asynchronous frame path, `Drag`, `Click`, `Wheel`, `Diagnostic`,
   `Annotations`). `WorkerExecutorChannel` calls the host through `WorkerExecutorInterop`: byte arrays travel as
   memory views copied before any await, `float[]` roughness as `double[]`, lists as arrays, and the creation
   options, statistics, timings and shaders as JSON written or read without reflection (`ExecutorOptionsJson`,
   `WebGpuJsonContext`). Public host input: `ResizeAsync`, `PointerAsync` (`HostPointer`) and `WheelAsync`.
   Downloads and annotations need a page. Tests: 873 passed, 107 skipped, 0 failed. End to end: Ultima's
   `/graphics-game` page, built against a local pack of this commit, started the renderer in a module worker on a
   transferred `OffscreenCanvas` (ready about 1 s after load on the real GPU, no console errors), drew the engine
   terrain and walked the player with keys forwarded from the page; the same scene on the main thread (Blazor
   `WebGpuView`) was ready in about 0.75 s.
4. In progress (2026-12-02): implemented and validated in the browser; the phone measurement follows. Viewer option
   `worker=1` renders in a dedicated worker; see the evidence below.
5. Pending. Ultima consumes the worker host (tracked in its plan); publish, then convert this plan into an activity.

Next action: checkpoint 4.
