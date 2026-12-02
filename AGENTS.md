# Agent instructions: Sufficit.Graphics

Public MIT library on NuGet (`Sufficit.Graphics*`): a C# 3D scene model, glTF/OBJ, character physics, and a WebGPU
renderer for Blazor. First consumer:
[Ultima](https://github.com/sufficit/sufficit-game-ultima).

## Scope

A Blazor PBR visualisation component (product viewers, configurators, digital twins, 3D dashboards), not a game
engine. Decided on 2026-11-29; see the [market evaluation](docs/activities/202611301442-market-evaluation.md) and the
scope in [docs/PLAN-GRAPHICS.md](docs/PLAN-GRAPHICS.md) (revised 2026-11-30: Ultima draws the game with this renderer).

- A feature enters this repository only if a visualiser would also use it. Game-only needs (ragdolls, stepping,
  retargeting) live in Ultima or in a separate package. Ultima is the test bed, not the scope.
- Rain, water, wind and volumetric fog are frozen: keep them working, do not extend them.
- There is one renderer. The Babylon.js backend was removed on 2026-11-29; a browser without WebGPU gets the message
  built by `WebGpuAvailability` (wording decided in C#, facts from the executor's `probe()`), never a second backend.
- Render bundles wait for a real-GPU measurement that asks for them; GPU culling of large instance sets (C29) and crowd
  levels of detail (C28) were measured before they went in
  (`tools/bench/gpu-bench.mjs`). Clustered lighting was requested by the maintainer and measured in C15k (260 lights on
  the integrated GPU: 26 to 28 fps clustered, 5 fps looping over every light).

## Working agreement

- Talk to the maintainer in Brazilian Portuguese. Write code, comments, docs, commit messages and UI text in English.
- After a validated change, commit and push directly to `main`. Do not wait for a separate request.
  Do not include files from other tasks.
- Every push to `main` publishes the packages to nuget.org as `1.0.<run number>` (Trusted Publishing policy
  `sufficit-graphics`, pattern `Sufficit.Graphics*`) and deploys the viewer to GitHub Pages.
  Use `[skip ci]` for docs-only commits.
- Plans live in `docs/PLAN-*.md`. Record each checkpoint with its evidence: measurements, screenshots described in
  words, test counts. When every checkpoint of a plan is done, move it to
  `docs/activities/YYYYMMDDHHmm-<description>.md`, update links and delete the plan.
- Scripts start with an English header: `Purpose`, `Usage`, `Last modified`.
- The Basis Universal transcoder (KTX2 textures) is the one third-party binary the packages ship. It is not in
  the repository: `Sufficit.Graphics.WebGpu.csproj` downloads its browser build at restore from a pinned upstream commit
  and verifies its SHA-256 (`wwwroot/basis/`, git-ignored); `Sufficit.Graphics.WebGpu.Native.Ktx2.csproj` does the same
  with its WASI build from the same commit (`basis/`, git-ignored) and embeds it, run in Wasmtime. Updating it means
  changing the commit, every hash and `THIRD-PARTY-NOTICES.md` together; `CompressedTextureTests` and
  `NativeTextureDecodingTests` check that they agree. A build that says the transcoder
  was downloaded after `wwwroot` was read only needs to run again.
- Do not commit third-party binaries:
  - Render Fidelity goldens, HDR environments and Quaternius packs stay local or are linked.
  - Khronos sample assets are downloaded for tests, not committed.

## Code layout (enforced by `SourceLayoutTests`)

- One class or record class per C# file, at most 400 lines.
- Split large types with `partial`, and move nested classes to their own partial file
  (`Type.Nested.cs`) without changing their visibility.
- `TreatWarningsAsErrors` is on; XML docs are required on public members of packable projects.

## Architecture rules

- **C# decides, JavaScript executes.** Everything that needs a decision lives in C#: WGSL sources, culling, batching,
  sorting, cascades, light and shadow matrices, light clusters, environment preparation, packet layout. The JS executor
  (`wwwroot/*.js`) only creates GPU objects by id and replays the frame packet.
- **The packet is self-describing.** The header carries every section size (header, globals, object, draw and
  shadow-draw sizes, counts, flags). JS must never hard-code a layout constant. A mismatch broke rendering twice.
  When adding a section, add a header word, update `PacketReader` in the tests and `PacketLayout` in the native
  executor, and document the word in `FrameBuilder.Build`.
- **Passes are data.** `PassGraph` (the last packet section) lists every pass and copy of the frame in submission
  order with its attachments, load and store operations, bind group roles, pipeline table and draw slice. The executors
  walk it (`runGraph`/`graphPass` in JS, `RunGraph`/`GraphPass` natively) and must not hard-code a pass sequence. A new
  pass is a new entry built in C#; only a new kind of target, pipeline table or named operation (scene copy, tint copy,
  bloom, output) needs executor code, in both executors.
- **Two executors, one packet.** `src/Sufficit.Graphics.WebGpu.Native/NativeExecutor*.cs` ports the JS executor function
  by function (same names, same order). Any change to `wwwroot/*.js` (a pass, a binding, a pipeline state) is mirrored
  there in the same commit; decisions stay in the shared C# (`FrameBuilder`, `GpuResources`, `EnvironmentUpload`).
- **Persistent object slots.** Objects are sent as deltas: only changed slots, in runs. The executor asks for
  `full` after a dropped packet or a new buffer. Keep entries deterministic so unchanged frames send nothing.
- **The scene is live.** `FrameBuilder.Sync` hashes the identity of nodes, meshes, primitives, materials, skins and
  lights every frame, flattens again when it changes and registers new resources in `GpuResources`; the renderer
  uploads what lies beyond its cursors before the frame is built. Materials edited in place are found by comparing
  their uniform. Anything a frame refers to must be registered in `Sync`, never lazily inside `Build`. Geometry edited
  inside an existing primitive is not detected (assign a new primitive), and unused GPU resources are only freed by
  `LoadAsync`.
- **Frames are synchronous on WebAssembly.** The executor calls `FrameExports.Frame` and reads the packet in place
  (`FrameExports.Packet`, a pinned view of the builder's buffer). `WebGpuRenderer.TryFrame` answers -1 when something
  must be awaited (an asynchronous frame callback, an environment, an upload) and that frame goes through the
  asynchronous `Callbacks.OnFrame`, which is also the only path on Blazor Server. Keep both paths equivalent.
- **Steady frames allocate nothing.** The frame builder's types reuse their lists, the pooled `DrawItem` objects, the
  cascade arrays and the packet buffer. No LINQ, no `new` and no boxing in per-frame code; `FrameAllocationTests` fails
  above 4 KiB per frame (0 bytes since M13).
- **One owner per responsibility in the frame builder.** `FrameBuilder` orchestrates the frame and writes the header;
  `FrameScene` (sync, world matrices), `PartTable`/`ObjectSlots` (draw items, persistent slots), `PartCollector`
  (posing), `DrawBatcher` (culling, batching), `FrameLights` (lights, clusters), `CascadeShadows`, `SpotShadowPlanner`,
  `PointShadowPlanner`, `ShadowPasses`, `TintPasses`, `ShadowResidency` (shadows), `WaterPasses` (water, mirror) and
  `GlobalsWriter` each own their state. A refactor must keep `PacketGoldenTests` green (every packet byte for byte); an
  intended packet change regenerates `fixtures/packet-golden.txt` in the same commit.
- **Conventions.**
  - Right-handed, +Y up, metres.
  - `System.Numerics` row-vector matrices: glTF arrays map element by element, and WGSL reads the uploaded memory
    as the transpose, so `M * v` in WGSL equals `v * M` in C#.
  - glTF light units: candela and lux, radiance without a π factor.
  - Default gravity is 9.8 m/s².
- Wind, rain, fog and water belong to `Scene.Weather` and `Scene.Water` in the core. Renderers and physics read the
  same formulas: `Wind.GustFactor` in C# matches `gust()` in WGSL.

## WGSL pitfalls

- Avoid WGSL reserved words as identifiers (`from`, `target`, `type`, `module`, ...). `WgslSourceTests` checks every
  shader; add new shaders to its list.
- Module-scope declarations are order independent, so helpers may follow their users. Keep derivatives
  (`textureSample`, `dpdx`) in uniform control flow: sample before any `discard` or branch.
- Use a separate bind group when a pass writes a texture that its shaders also read (shadow stand-in, read-only
  depth for water).
- Put every optional path of the scene shader behind a `ShaderFeatures` bit (`if (feature(F_...))`): mobile GPUs size
  registers for the largest path whether it runs or not, and a loop that never ran made every pixel 3x slower on a
  Mali-G72 (C21). Material bits come from `ShaderFeatureSet.Of` (pipeline key), scene bits from header word 41. A
  clear bit must only remove code that would have had no effect; never use `discard` outside the `F_MASK` and
  `F_CLIP_PLANE` paths (it turns off early depth testing on tile-based GPUs). Scene pipelines are compiled per value of
  the scene bits (a variant); after the first frame of a load, new variants compile asynchronously while frames keep
  drawing, and header word 42 names likely bits to prepare ahead of time (C22). Never compile a scene pipeline
  synchronously in a frame outside that first one (offscreen native `Render` excepted: it must return the exact frame).

## .NET pitfalls

- Run the tests in Debug and Release: `dotnet test` and `dotnet test -c Release`. A .NET 10 JIT bug (on-stack
  replacement) crashed Release builds when a method was called directly on a struct returned by another call inside
  a hot loop. Keep such temporaries in locals, and mark per-frame hot methods
  `[MethodImpl(MethodImplOptions.AggressiveOptimization)]`.
- `global.json` pins the .NET 10 SDK. GitHub runners ship SDK 11, which asked for the `wasm-tools-net10` workload.
  The viewer's WASM AOT is opt-in with `-p:ViewerAot=true`, and only the Pages workflow passes it.

## Validation

- Tests: [tests/README.md](tests/README.md) has the tiers, environment variables and how to add a test. Tiers are
  selected by the `Category` trait (`Gpu`, `Samples`, `Blender`, `Benchmark`; none means pure unit), and
  `TestCategoryTests` fails when a test that needs a GPU, samples or Blender lacks its trait. Folders follow the area
  under test (`Core/`, `Formats/*`, `WebGpu/*`, `Native/`, `Physics/`), helpers live in `Infrastructure/`.
  - Unit tier: `dotnet test tests/Sufficit.Graphics.Tests --filter "Category!=Gpu&Category!=Samples&Category!=Blender"`,
    in Debug and with `-c Release`. `dotnet test Sufficit.Graphics.slnx` runs everything and skips what this machine lacks.
  - Coverage: `tests/coverage.sh [unit|gpu|samples|all] [Debug|Release]` (coverlet and ReportGenerator); the baseline
    per assembly is in tests/README.md, with no threshold yet.
  - CI has one job per tier (`unit`, `gpu`, `samples`); packages are packed and published when the Linux jobs are green.
    Windows and macOS run in separate `unit-other` and `gpu-other` jobs that the build does not depend on (maintainer
    decision 2026-11-30: stabilise them gradually; a failure or a cancelled runner there never blocks publishing).
- Assets: `dotnet run --project tools/Sufficit.Graphics.Cli -- inspect <dir>` loads and round-trips every
  glTF/GLB (including Draco), OBJ, FBX and USD file. FBX and USD need Blender on the `PATH` or in `SUFFICIT_BLENDER`.
- Third-party samples for the Draco and FBX/USD tests: `tests/samples/fetch-samples.sh` downloads them to
  `tests/samples/downloads` (ignored). Those tests skip without the samples or Blender. CI caches the samples in its
  `samples` job and has no Blender.
- Browser: publish the viewer, serve `publish/wwwroot`, and drive headless Chrome with SwiftShader WebGPU. Use these
  flags: `--enable-unsafe-webgpu --enable-features=Vulkan --use-vulkan=swiftshader --use-webgpu-adapter=swiftshader --use-angle=swiftshader --enable-unsafe-swiftshader`
  (without the ANGLE flags the device can be lost). Capture screenshots and check the console for WGSL and
  validation errors.
- Viewer query options: `demo=live|forest|lake|night|lights|glass|crowd|meadow|terrain` (`count=` trees, lights, characters or grass clumps; crowd: `nodes=1`, `names=1`, `shadowlod=0`; meadow: `culling=cpu|gpu`, `grassshadow=<m>`; terrain: `composed=1` baked on the CPU, `terrainq=high|medium|low`), `sky=noon|morning|sunset|dusk|night|<hours>` (`lat=`, `day=`, `haze=`, `moonphase=`, `stars=`, `adapt=0`, `skybg=0`, `daycycle=<s per day>`, `skyq=high|medium|low`, `skyangle=`, `skyinterval=`, `skybudget=`), `model=<url>`, `clip=`, `preset=fidelity`,
  `env=<url.hdr>`, `skybox=1`, `tonemap=`, `exposure=`, `envint=`, `envrot=`, `bg=r,g,b`, `embed=1`, `still=1`, `variant=<name|index>`, `annotations=1`, `readback=1` (pixel readback probe of `tests/visual/readback.mjs`), `worker=1` (render in a dedicated worker: the viewer's own .NET runtime without Blazor on a transferred `OffscreenCanvas`, the page keeps the UI; every other option applies), `wind=`, `winddir=`, `rain=`, `fog=`,
  `debug=<DebugView>` (`basecolor`, `roughness`, `shadingnormal`, `uv0`, `shadowcascades`, `lightclusters`, `wireframe`, `overdraw`, ...), `stats=1|open` (the `<WebGpuDiagnostics>` overlay), `inspector=1` (the `<SceneInspector>` panel), `shaders=<url>` (WGSL hot reload from `<url>/<name>.wgsl`), `gputiming=0` (no timestamp queries), `budget=<MiB>` (memory budget diagnostic), `labels=1` (GPU object labels and pass debug groups), `dpr=<n>` (largest pixel ratio, 0 for the screen's; default 2), cost experiments (`shadows=0`, `tshadows=0`, `pshadows=`, `sshadows=`, `sshadowsize=`, `pshadowsize=`, `taps=4|16`, `maxlights=`, `shadowcache=0`, `cascadeinterval=`, `lightstep=`, `dynshadow=`, `cascades=`, `bloom=`, `ao=`, `aoq=automatic|high|medium|low`, `msaa=1`, `shadowsize=`), quality (`device=desktop|mobile`, `f16=0|1`, `dynres=0|<target ms>`, `minratio=<n>` (smallest canvas pixel ratio dynamic resolution reduces the canvas to; default 1), `minscale=<n>` (smallest render scale; default 0.5); the status line ends with `scale n%` while dynamic resolution renders below the canvas, `canvas ratio r` while it has reduced the canvas, and `quality ...`, `RenderQuality.Summary`), and a fixed camera with `radius=`, `fov=`, `elev=`, `azim=`, `tx=`, `ty=`, `tz=`. The status line shows draws,
  instances, updated objects, shadow maps drawn and cached, resident and released GPU resources, packet size, the C#/JS time per frame and, with
  timestamp queries, `GPU n ms (pass ms, ...)`.
- Real GPU: `node tools/bench/gpu-bench.mjs <wwwroot> [--gpu real|swiftshader] [--uncapped] [--precise] [--shots <dir>] [--query <viewer query>]...` prints
  adapter, frames per second, draws, C#/JS milliseconds and GPU milliseconds per pass per scenario, and clicks the canvas to check picking. On
  the maintainer's desktop its flags give a real adapter (AMD RDNA 2 integrated) in headless Chrome.
- Headless Chrome on NVIDIA: `--use-vulkan=native --disable-vulkan-surface` are required, or WebGPU silently gets the
  SwiftShader adapter while the status line still shows 60 fps. Always read the adapter name in the result. Where the
  machine has no DRM render node for the GPU, page screenshots of the canvas are black even though the GPU draws
  correctly: capture with `node tools/bench/gpu-capture.mjs <wwwroot> <out dir>`, which copies the canvas texture on
  the GPU and compares each scenario with its golden.
- Pixel readback: `node tests/visual/readback.mjs <wwwroot>` checks `ReadPixelsAsync` on the main thread, through the
  worker host's channel and in the viewer's rendering worker (`worker=1`, a real `Worker`) against page screenshots, and
  that steady frames allocate nothing in either runtime (tests/README.md).
- Visual regression: `tests/visual/fetch-models.sh <wwwroot>` then `node tests/visual/run.mjs <wwwroot>` (after
  `npm ci --prefix tests/visual`); `--worker` renders every scenario in the rendering worker against the same goldens. The
  Pages workflow runs both in parallel and blocks the deploy on a regression. After an intended visual change, regenerate
  with `--update` (main thread only) and commit the new goldens with the change.
- Frame callbacks on Mono WebAssembly: a completed `async ValueTask` method still allocated (80 bytes per frame AOT, 208
  interpreted, where CoreCLR allocates nothing). Per-frame callbacks complete synchronously without an async method and go
  async only when they must await (`ViewerSession.AdvanceAsync`/`WhenStatus`).
- Fidelity: compare against the Khronos glTF Render Fidelity goldens using their scenario (HDR, camera at
  (0, 0, r), 45° fov, `preset=fidelity`), and report RMS dB against Blender Cycles next to the other engines.
  `tools/fidelity/render.mjs` is our renderer for the Khronos generator (command protocol; black and white captures
  give the transparent background), `render-all.mjs` runs every scenario in parallel, and `tools/fidelity/score.mjs`
  scores goldens with the generator's metric. Latest results: [docs/FIDELITY-RESULTS.md](docs/FIDELITY-RESULTS.md).
- Native: `dotnet run --project tools/Sufficit.Graphics.Cli -- render <model.glb|demo:forest|demo:night|demo:lake|demo:glass> out.png`
  with the viewer's options (`--preset fidelity --radius 3 --fov 45`, `--debug <DebugView>`, `--compare <golden.png>` prints
  the visual-test metric). Dawn needs libc++ on Linux (`apt install libc++1`); `VK_ICD_FILENAMES=/usr/share/vulkan/icd.d/lvp_icd.json`
  forces Mesa's CPU lavapipe. `NativeRenderer.Diagnostics` lists WGSL and validation errors as `WebGpuDiagnostic` (error
  scopes; Dawn's uncaptured-error callback does not reach managed code, see `docs/upstream/webgpusharp-uncaptured-error.md`);
  `Messages` is their text. GPU tests
  are skipped when there is no adapter;
  `SUFFICIT_GRAPHICS_MODELS=<dir with DamagedHelmet.glb>` enables the parity test against the browser golden.
  WebP is decoded natively by a managed decoder; KTX2 needs `Sufficit.Graphics.WebGpu.Native.Ktx2`
  (`new NativeRendererOptions().UseKtx2()`), otherwise those textures are white with a message naming the package.
- Frame captures: `sufficit-graphics replay <file.sgcap> out.png [--compare golden.png]` replays a capture recorded in
  the browser (`WebGpuRenderer.CaptureAsync`, the overlay's download button) or natively (`render ... --sgcap`). The
  recorder lives in `FrameRecorder`, the format in `FrameCapture`; a new executor call must be recorded there too.
- WGSL hot reload: `sufficit-graphics shaders <dir>` exports the modules; `render ... --shaders <dir>`, the desktop
  sample's `--shaders <dir>` (reloads on save) and `NativeRenderer.ReloadShaders`/`WebGpuRenderer.ReloadShadersAsync` use
  edited copies. A new module goes into `WgslSources.Names` and both executors read it from the shader dictionary.
- Windowed: `dotnet run --project samples/Sufficit.Graphics.Desktop -- <model|demo:...> [--frames n] [--spin deg/s]`
  (SDL3; left drag orbits, wheel zooms, Space pauses, N next clip). Without a desktop session, run it in `Xvfb` with
  `SDL_VIDEO_DRIVER=x11` and lavapipe (RADV cannot present without DRI3) and capture with `import -window <id>`.
  `NativeGpu` in the tests skips GPU tests without an adapter; `SUFFICIT_GRAPHICS_REQUIRE_GPU=1` (CI) makes that a
  failure. CI runs them on lavapipe (Linux), WARP (Windows, Direct3D 12) and the macOS runner's Metal device. Without
  root, `LD_LIBRARY_PATH` can point at libc++/libunwind from the Android NDK (tests/README.md).
- On the maintainer's Linux desktop Chrome, WebGPU has no adapter by default, so the viewer shows the "no usable
  graphics adapter" panel there. Real-GPU validation uses the benchmark tool above, which starts Chrome with a Vulkan
  adapter.

## Where things are

- `docs/PLAN-GRAPHICS.md` holds the active plan: scope, packages, architecture summary, decisions and what is pending.
  Completed checkpoints and their evidence are in `docs/activities/`; `docs/README.md` indexes every document.
- `docs/RESEARCH-SIMILAR-PROJECTS.md` and `docs/RESEARCH-RENDERER-COMPARISON.md` hold the research and the renderer
  roadmap (R1 to R7).
- `src/Sufficit.Graphics.WebGpu/FrameBuilder.cs` builds the frame packet with the types listed under the architecture
  rules. `WgslShaders*.cs` holds the shaders.
  `wwwroot/sufficit-graphics-webgpu*.js` is the executor.
- `samples/Sufficit.Graphics.Viewer` holds the demos and the query options.
- `skills/sufficit-graphics/SKILL.md` (linked from `.claude/skills/sufficit-graphics`) explains usage, telemetry and debugging.
- `src/Sufficit.Graphics.WebGpu.Native` holds the desktop executor (WebGPUSharp over Dawn) and `NativeRenderer`;
  `tools/Sufficit.Graphics.Cli/RenderCommand.cs` is the offscreen `render` command and `samples/Sufficit.Graphics.Desktop`
  the windowed sample (SDL3 from `ppy.SDL3-CS`; the packages take window handles and depend on no windowing library).
