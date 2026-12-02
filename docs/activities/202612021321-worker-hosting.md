# Worker hosting (checkpoints 1 to 5)

Moved from `docs/PLAN-WORKER-HOSTING.md` on 2026-12-02. Checkpoints 1 to 4 are done (last: 2026-12-02, `74f163c`).
Checkpoint 5 was verified against the deployed Ultima application on 2026-12-02 (evidence below).

Objective: let the WebGPU renderer run in a dedicated worker on an `OffscreenCanvas`, driven by a .NET runtime that
is not Blazor, while the current Blazor path keeps working unchanged. A visualiser gains a UI thread free of frame
work; Ultima needs it to draw the game in its rendering worker (decided by the maintainer on 2026-11-30, see
[Ultima's renderer plan](https://github.com/sufficit/sufficit-game-ultima/blob/main/docs/PLAN-GRAPHICS-RENDERER.md)).

## Starting point (before checkpoint 1)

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
4. Done (2026-12-02). The viewer's `worker=1` renders in a dedicated worker; the main-thread path renders as before.
   - Architecture. The Blazor page keeps the UI (`Pages/WorkerView.razor`): it transfers its canvas
     (`transferControlToOffscreen`) to a module worker, `wwwroot/viewer-worker.js`, which imports the app's own published
     `_framework/dotnet.js` and calls `dotnet.create()` without Blazor. Since .NET 10 the boot configuration is inlined in
     `dotnet.js`, so the worker loads the files the page already cached: no second project, no second download, one AOT
     compile. A separate `Microsoft.NET.Sdk.WebAssembly` project (Ultima's way) would have doubled the published runtime
     and the AOT build for no gain in a sample. The worker calls `[JSExport]` entry points (`ViewerWorker`: `Start`,
     `Resize`, `Pointer`, `Wheel`, `Command`, `File`, `ProbeGo`). The query, scenes, lighting, per-frame update and status
     line moved from `Index.razor` into `ViewerSession` (with `ViewerOptions`), which both paths build from the same
     address. The page's `viewer-worker-page.js` forwards the canvas's CSS size (`ResizeObserver`), pointer and wheel
     events in CSS pixels, the bar's controls and chosen files; it writes the status line the worker posts, places labels
     with `receiveAnnotations` (C28), and saves `PostPixelsAsync` frames (C34) and `.sgcap` captures.
   - Query options. Every option of the main-thread path applies: demos (`demo=live|forest|lake|night|lights|glass|crowd|
     meadow|terrain` and their options), `model=` (glTF, GLB, OBJ, Draco), files opened with the bar, `env=`, `sky=` and its
     options, quality (`device=`, `f16=`, `dynres=`, `minscale=`, `minratio=`, `dpr=`, `msaa=`, `skyq=`, `terrainq=`), cost
     experiments, `debug=`, `preset=fidelity`, a fixed camera, `annotations=1` (clickable hotspots), `names=1`, `stats=1|open`
     (`WorkerDiagnostics` draws a snapshot the worker writes, `WorkerOverlay`, with debug view, cost toggles, Frame PNG and
     `.sgcap`), `readback=1`, `shaders=`, `labels=1`, `budget=`. Gap: `inspector=1` (the scene inspector reads the scene
     graph, which stays in the worker). The bar's balance-demo, clip, speed and variant controls are commands to the worker.
   - Allocation. Steady frames allocate nothing in either runtime with the AOT build. On Mono WebAssembly the viewer's
     `async ValueTask` frame callback allocated 80 bytes per frame AOT (208 interpreted) although it completed
     synchronously (CoreCLR: 0); both paths now go through `ViewerSession.AdvanceAsync`/`WhenStatus`, which use an async
     method only when the status line awaits statistics. Found by counting allocations per step of `TryFrame` in an
     instrumented AOT build (the frame callback was the only step that allocated).
   - Tests. `tests/visual/run.mjs --worker` renders every scenario with `worker=1` against the main thread's goldens: 18 of
     18 at a mean difference of 0.00 with 0.00% of pixels off (Release, interpreted and AOT), so no scenario needed a
     tolerance; the main thread stayed at 18 of 18, 0.00. `tests/visual/readback.mjs` adds a page with the probe in the
     worker: output against its screenshot 0.000, region equal to the crop, linear scene finite at 640x440 RGBA16F, worker
     output against the main thread 0.000, a raw texture updated in place, and steady frames with the status line held
     allocating 0 bytes per frame on the main thread and in the worker (AOT; an interpreted build only reports it). The
     Pages workflow runs the main-thread and worker regressions as parallel jobs after one publish, then deploys.
     Unit tests: `ViewerOptionsTests` (query parsing, options, same quality decision for the same address on either
     path), `ViewerSessionTests` (crowd labels, model fetched relative to the page and annotated, fallback, frames without
     a renderer, the status line format), `WorkerControlsTests`, `WorkerOverlayTests`, `RendererFrameAllocationTests`
     (the renderer's whole C# frame over a fake executor channel, `WebGpuRenderer.Create`, internal: 0 bytes per frame,
     also with the viewer's callback). Unit tier 1327 passed in Debug and Release (`PacketGoldenTests`,
     `FrameAllocationTests`, `TestCategoryTests`, `SourceLayoutTests` included); Gpu tier 67 passed and 8 skipped in Debug
     and Release on RADV. Checked by hand in headless Chrome: drag orbits, the wheel zooms, a click picks the same node at
     the same distance as on the main thread, hotspots open their label, 30 of 30 crowd names placed, the balance demo's
     push and profile, resize, the overlay's debug view, Frame PNG (81 KB) and `.sgcap` (5.98 MB) downloads.
   - Desktop (`tools/bench/gpu-bench.mjs --gpu real`, AMD RDNA 2 integrated, AOT build, 1280x720; "page busy" is the page
     main thread's task time over 8 s, CDP `Performance.getMetrics`): vsync-capped DamagedHelmet / forest 2,000 / crowd 200:
     60 / 60 / 60 fps on both paths, page busy 3.3% / 13.3% / 5.2% on the main thread against 0.1% / 0.1% / 0.1% with the
     worker. Uncapped: 147 / 105 / 118 fps (GPU 5.7 / 8.0 / 6.9 ms) against 146 / 102 / 120 fps (GPU 5.5 / 8.1 / 6.8 ms),
     page busy 99.8 to 99.9% against 0.1%.
   - Phone (Galaxy A51, Mali-G72, Chrome over CDP, 411x650 with `dynres=0&dpr=1`, AOT build, three 4 s samples after 10 s,
     two passes in opposite orders because the phone heats): DamagedHelmet 55 to 60 fps (GPU 14.0 ms) on the main thread
     and 58 to 59 (GPU 16.8 to 17.0) in the worker, page busy 36 to 37% against 1.9 to 2.9%; hot, worker first: 41 to 45
     fps (GPU 19.6 to 23.2) against 40 to 41 (GPU 22.9 to 23.9), busy 1.8 to 3.3% against 40.5 to 41.8%. Forest 2,000: 22
     to 26 fps (C# 27 to 29 ms, GPU 38 to 44) against 17 to 22 (C# 30 to 37, GPU 41 to 46), busy 75 to 81% against 1.4 to
     2.7%; hot, worker first: 11 to 21 fps (GPU 47.6 to 47.9) against 15 to 19 (GPU 41.8 to 44.1, one sample 212), busy 1.4
     to 3.3% against 61 to 65%. Crowd 200: 34 fps (C# 8.5 ms, GPU 28) against 32 to 37 (C# 6.7 to 9.0, GPU 29.5 to 30.2),
     busy 52 to 54% against 2.0 to 3.2%; hot, worker first: 34 to 36 against 32 to 34 fps, busy 2.1 to 2.9% against 46 to
     54%. The worker frees the page's thread (busy at most 3.3% in every sample) at the same frame rate within the phone's
     thermal noise; the forest's GPU frame read 5 to 10% longer in the worker in both orders, not explained yet (the
     worker's canvas presentation is a candidate).
   - CI: on `60a7f83` the Pages workflow's worker leg passed (18 of 18) and so did the main-thread regression, but
     `readback.mjs` timed out on its main page: the runner draws the probe's scene at 0 to 1 fps under SwiftShader and the
     allocation windows waited for 24 frames. The windows are now 3 and 11 frames (difference over 8), the probe's report
     may take 15 minutes and the visual jobs 60; locally (AOT) every check passed again, 0 bytes per frame on both paths.

## Delivery

- Checkpoint 1 (2026-11-30): `789ad52`, [CI #95](https://github.com/sufficit/sufficit-graphics/actions/runs/46508619354)
  (`1.0.95`; macOS jobs cancelled, not gating).
- Checkpoint 2: `8ba1226`, [CI #96](https://github.com/sufficit/sufficit-graphics/actions/runs/46509615905), `1.0.96`.
- Checkpoint 3: `c18feaa`, [CI #97](https://github.com/sufficit/sufficit-graphics/actions/runs/46510259621), `1.0.97` (macOS GPU job cancelled, not gating);
  the first worker run recorded in `6629e30` [skip ci].
- Checkpoint 4: `60a7f83`, [CI #120](https://github.com/sufficit/sufficit-graphics/actions/runs/46921219026) (`1.0.120`; the Pages workflow's readback probe timed out, see
  above), record `f51b34b` [skip ci], fix `74f163c`, [CI #121](https://github.com/sufficit/sufficit-graphics/actions/runs/46924763876) (`1.0.121`; macOS jobs cancelled, not
  gating) and [Pages #117](https://github.com/sufficit/sufficit-graphics/actions/runs/46924763895) (main-thread and worker regressions and the readback probe passed, viewer
  deployed).

## Checkpoint 5: Ultima uses the published host

Ultima's Pages deployment at `f940a665` serves the library host inside its terrain WASM
application. The game's Graphics route transfers an OffscreenCanvas to its rendering worker
by default. The worker passes the canvas and host module URL to the engine, which calls
`WebGpuRenderer.CreateAsync`. This applies to the Graphics route. Babylon remains the
site-wide renderer default in this deployment.
[Deployment](https://github.com/sufficit/sufficit-game-ultima/actions/runs/46955826624),
[worker bootstrap](https://github.com/sufficit/sufficit-game-ultima/blob/f940a6650b598f9e2ed7be23fc082202bb524502/src/wwwroot/js/graphics-worker.js),
[engine entry point](https://github.com/sufficit/sufficit-game-ultima/blob/f940a6650b598f9e2ed7be23fc082202bb524502/engine/Ultima.Terrain/Graphics/BrowserExports.Graphics.cs).

A fresh headless Chrome session opened the deployed Graphics route on the AMD RDNA 2
adapter. With multiplayer connections blocked, the page reached its worker-ready state
and the worker reported 25 terrain chunks and 643 draws. This was a rendering smoke
test. Both Ultima projects pin `Sufficit.Graphics.WebGpu` to 1.0.98. The deployed host module matched the one in its 1.0.98 NuGet package byte for byte
(SHA-256 `9fb1fca928ea141099417ec98ca74ea6cfc877549cbb16d3a833576960be4221`). Upgrading to the
worker diagnostic fix in 1.0.123 is a separate consumer change.
[Deployed route](https://sufficit.github.io/sufficit-game-ultima/graphics-game/),
[terrain package reference](https://github.com/sufficit/sufficit-game-ultima/blob/f940a6650b598f9e2ed7be23fc082202bb524502/engine/Ultima.Terrain/Ultima.Terrain.csproj),
[page package reference](https://github.com/sufficit/sufficit-game-ultima/blob/f940a6650b598f9e2ed7be23fc082202bb524502/src/Ultima.csproj).

The Graphics scene's lighting update adjusts the sun direction and environment intensity.
It places the sun and moon as emissive meshes. This consumer path does not request a
new procedural environment cube on each change of sunlight, so the A51 forest's GGX
update timings cannot be attributed to the deployed game.
[Lighting update](https://github.com/sufficit/sufficit-game-ultima/blob/f940a6650b598f9e2ed7be23fc082202bb524502/engine/Ultima.Terrain/Graphics/GraphicsGameScene.Lighting.cs),
[sky meshes](https://github.com/sufficit/sufficit-game-ultima/blob/f940a6650b598f9e2ed7be23fc082202bb524502/engine/Ultima.Terrain/Graphics/GraphicsGameScene.Sky.cs).
