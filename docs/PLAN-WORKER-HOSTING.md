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

1. Pending. Executor channel in C#: one internal type owns every call to the executor and every callback, with the
   Blazor transport as its first implementation. No behaviour change; the packet goldens and visual regression stay
   identical.
2. Pending. Host-neutral executor: accept an `OffscreenCanvas`; take the drawing size and pixel ratio from the host
   (`resize(width, height, pixelRatio)`) when there is no DOM element; take pointer and wheel input from host calls
   instead of canvas listeners; use `globalThis` for the diagnostics hook.
3. Pending. JSImport/JSExport transport for a plain .NET WebAssembly runtime (no Blazor), created from a `JSObject`
   canvas inside a worker; callbacks through `[JSExport]` entry points keyed by renderer id.
4. Pending. Viewer sample option that renders in a worker, and a visual regression run on that path.
5. Pending. Ultima consumes the worker host (tracked in its plan); publish, then convert this plan into an activity.

Next action: checkpoint 1.
