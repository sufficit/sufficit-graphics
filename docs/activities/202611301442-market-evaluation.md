# Market evaluation and follow-up work (M1 to M14)

Moved from `docs/PLAN-MARKET-EVALUATION.md` on 2026-12-02 when the plans were consolidated. M1 to M14 are done except
M9's registration in the Khronos Render Fidelity project, which waits for an external review and is tracked in
[PLAN-GRAPHICS.md](../PLAN-GRAPHICS.md#pending). The decisions below are also merged into the plan's Decisions.

Evaluation date: 2026-11-29. Subject: the repository at commit `c484c81` (packages 1.0.21 on nuget.org, viewer
deployed to GitHub Pages, CI green). This document records an independent review of the result, the architecture
and the engineering, compares the library with the projects that aim at the same goal, and turns the findings
into checkpoints.

Related documents: [PLAN-GRAPHICS.md](../PLAN-GRAPHICS.md) (active plan and decisions),
[RESEARCH-SIMILAR-PROJECTS.md](../RESEARCH-SIMILAR-PROJECTS.md) and
[RESEARCH-RENDERER-COMPARISON.md](../RESEARCH-RENDERER-COMPARISON.md) (renderer roadmap R1 to R7).

## Scores

| Axis | Score | Summary |
|---|---|---|
| Result | 6/10 | Many features in two days, almost none proven on a real GPU |
| Architecture | 7.5/10 | Strong central idea; the executor is growing in the wrong direction |
| Engineering | 6.5/10 | Good test discipline; weak hot path and versioning |
| As a general engine against the market | 3/10 | three.js, Babylon.js and Unity are years ahead |
| In the niche "C#-first 3D in Blazor" | leading candidate | Every direct rival is alpha or preview |

## Method

- Read the repository: `README.md`, `AGENTS.md`, the three documents in `docs/`, `FrameBuilder*.cs`,
  `WebGpuRenderer*.cs`, the JavaScript executor, the workflows and the tests.
- Measured the code: about 8,700 lines of C# (6,900 in `src`, 1,500 in tests), 588 lines of JavaScript in the
  WebGPU executor, 25 commits between 2026-11-28 and 2026-11-29.
- Ran `dotnet test Sufficit.Graphics.slnx -c Release` on the local working tree.
- Queried nuget.org (versions and download counts), the GitHub API (stars, CI runs) and the live viewer.
- Searched the web for C#/Blazor WebGPU projects and for the .NET WebAssembly threading status.

## Evidence collected

| Item | Value |
|---|---|
| Published version | `Sufficit.Graphics*` 1.0.21; 21 versions in two days (every push to `main` publishes) |
| Downloads of `Sufficit.Graphics` | 427 |
| GitHub | 0 stars, 0 forks, 0 open issues |
| CI at `c484c81` | `CI` and `Viewer (GitHub Pages)` both succeeded |
| Viewer | `https://sufficit.github.io/sufficit-graphics/` answers 200 |
| Tests at `c484c81` | Green in CI |
| Tests on the local working tree | 216 passed, 8 failed of 224. The tree held uncommitted work from another session (point-light shadows, 20 files). The failures are `IndexOutOfRangeException` in `PacketReader`, which was behind the new header. Not a defect of the published commit |

Download counts of the compared packages on the same day:

| Package | Downloads |
|---|---|
| Veldrid | 6,066,401 |
| SharpGLTF.Core | 1,579,223 |
| HelixToolkit.SharpDX.Core | 372,513 |
| Silk.NET.WebGPU | 364,511 |
| Evergine.Framework | 145,973 |
| nkast.Xna.Framework.Blazor (KNI) | 14,533 |
| BlazorThree | 214 |

## Market

| Group | Projects | Position against Sufficit.Graphics |
|---|---|---|
| JavaScript engines | three.js, Babylon.js 9, PlayCanvas | Far ahead in every area. They only stop competing when the requirement is "the scene lives in C#" |
| C# engines with a web target | Unity, Evergine (experimental WebGPU template), KNI (MonoGame on Blazor WebAssembly, WebGL) | More mature, but heavy, and none is a Blazor component |
| WebGPU bindings for Blazor | WgpuSharp, WebGPUSharp, SpawnDev.ILGPU.WebGPU (compute only), Ab4d.SharpEngine (prototype) | The real direct rivals. None is stable. WgpuSharp now describes itself as a browser game engine with a scene editor |
| three.js wrappers for Blazor | BlazorThree, Kebechet.Blazor.ThreeJS, Blazor3D | They expose JavaScript objects and keep no model of their own |
| glTF for .NET | SharpGLTF | Much wider extension coverage than `Formats.Gltf` |

Gaps in [RESEARCH-SIMILAR-PROJECTS.md](../RESEARCH-SIMILAR-PROJECTS.md): it does not list KNI or Unity, and it
treats WgpuSharp only as a binding.

Not verified: the current state of web export in Stride and in Godot with C# (the search returned nothing), and
whether multithreaded WebAssembly shipped in .NET 10 (sources conflict).

## Findings

### Result

- **Fidelity.** MetalRoughSpheres scores -12.51 dB against the Blender Cycles golden, level with three.js
  (-12.50). DamagedHelmet scores -10.69 against -13.68 to -14.50 for the other engines, which is worse (lower is
  closer). The README quotes only the favourable number.
- **Performance.** The forest scene (4,000 nodes) costs 7.9 ms of C# per frame with AOT and 20.2 ms interpreted.
  That is half of a 16.6 ms frame spent building the packet. The JavaScript executor takes 0.1 to 0.4 ms, so the
  bottleneck is C#.
- **Real GPU.** Never measured. Every validation ran on SwiftShader (CPU). The main plan records this as pending.
- **Visual goldens.** Five scenarios, generated by the renderer itself. They catch regressions; they do not prove
  correctness.
- **Missing for real use.** Picking and ray casting, KTX2, Draco and meshopt, levels of detail, text and sprites.

### Architecture

- **Main strength.** The self-describing binary packet is a command buffer, the same design as the render
  threads of Filament and bgfx. It allows a native backend (wgpu through Silk.NET) and a worker without changing
  game code. This is the strategic asset.
- **GPU-independent scene.** It can be tested on a server without a browser. No Blazor rival offers this.
- **Static scene after `LoadAsync`.** `FrameBuilder` caches the mesh and light nodes in its constructor. Adding or
  removing a node requires clearing and uploading everything again. This blocks a game such as Ultima.
- **The "thin" executor is already 588 lines.** Each effect (water, bloom, rain) needs a new pass written in
  JavaScript. "C# decides, JavaScript executes" holds for data, not for passes.
- **Hand-kept layout.** The globals block has 740 words addressed by literal offsets (for example
  `Set(mirrored, 260, ...)`), kept in step with WGSL by hand. `AGENTS.md` records that a mismatch broke rendering
  twice.
- **Two backends.** The Babylon.js backend doubles the maintenance surface and is already behind (no morph
  targets).

### Engineering

- **Good.** 224 tests, warnings as errors, Trusted Publishing, visual regression that blocks the deploy, and a
  plan that records evidence.
- **Per-frame interop.** `invokeMethodAsync("OnFrame")` returns a `byte[]`: an asynchronous round trip and a copy
  on every frame.
- **Allocation in the hot path.** About 30 sites in `FrameBuilder*.cs` create lists, arrays or LINQ iterators per
  frame. On single-threaded WebAssembly the garbage collector turns this into stutter.
- **The 400-line rule.** `FrameBuilder` became 12 partial files, one of them 19 KB with lines beyond 150 columns.
  The rule is met while the class keeps too many responsibilities.
- **Versioning.** 21 `1.0.x` versions in two days, with an unstable API under a 1.x semantic version.
- **No formal benchmark.** A `Stopwatch` inside a test prints a number; no threshold fails the build.

## Scope (decided 2026-11-29)

Sufficit.Graphics is a **Blazor PBR visualisation component**: product viewers, configurators, digital twins and
3D dashboards for .NET teams. It is not a general game engine.

- Ultima stays as the test bed, not as the scope.
- Admission rule: a feature enters this repository only if a visualiser would also use it. Game-only needs live in
  Ultima or in a separate package.
- Frozen, kept as they are with no further evolution: rain, water, wind and volumetric fog.
- Out of this repository's queue: ragdoll handoff, capture-point stepping and animation retargeting (P1.3 and P2
  in [RESEARCH-SIMILAR-PROJECTS.md](../RESEARCH-SIMILAR-PROJECTS.md)).
- Only if real-GPU measurements (M1) ask for them: levels of detail, clustered lighting, GPU culling and render
  bundles.

## Checkpoints

Listed in priority order; identifiers are stable, so they are not sequential. Each one records its evidence when done.

- [x] M1. Validated on real GPUs (2026-11-29): one integrated (AMD Granite Ridge, desktop) and one discrete (NVIDIA
  RTX 3050, server), two vendors. Numbers and what they say are in [Real GPU](#real-gpu-2026-11-29). Not measured:
  a phone or tablet.
- [x] M2. Dynamic scenes (2026-11-29, `727746a`): nodes, meshes, materials and lights added, removed or replaced after
  `LoadAsync` are followed on the next frame with incremental uploads; materials edited in place are detected.
  - `FrameBuilder.Sync` hashes the identity of the structure each frame; `GpuResources.Include` and
    `RefreshMaterials` register what is new; `WebGpuRenderer.UploadPendingAsync` uploads beyond its cursors; object
    slots of removed nodes are reused.
  - 5 tests in `WebGpuLiveSceneTests`. Browser: `demo=live` edits the scene four times a second (38 shapes added, 12
    alive, 60 fps, 0 console errors) on the integrated GPU.
  - Limits: geometry edited inside an existing primitive is not detected (assign a new primitive); water surfaces are fixed
    at load.
  - Follow-up (2026-11-29): meshes, materials and textures that nothing references any more are released from the GPU
    (`GpuResources.Collect` on structure changes and material edits; the executor's `release`; ids are never reused).
    Hidden nodes keep theirs. 4 tests in `WebGpuReleaseTests`. Browser, `demo=live` on the integrated GPU for 30 s: 143
    shapes added, 12 alive, the GPU held a constant 29 resources while 260 were released, 60 fps, 0 console errors.
    Before, every shape stayed on the GPU until the next load. Morph deltas are not compacted, and the native renderer
    skips released ids but keeps their GPU objects until it reloads.
- [x] M14. Picking (2026-11-29, `17dbe5c`): `Scene.Raycast` (bounds, then triangles; skinned pose; back faces skipped
  unless double sided), `OrbitCamera.ScreenRay`, `WebGpuRenderer.Pick` and the `OnPick` event on `<WebGpuView>`.
  - 6 tests in `PickingTests`. Browser: a click at the centre of the canvas reports `node_damagedHelmet_-6514 at
    3.47 m` on DamagedHelmet and a crown at 324.41 m in the forest.
  - Known gap found on the way: the renderer does not flip the winding of nodes with a negative determinant, so a
    mirrored node is drawn inside out while picking treats it as glTF specifies.
- [x] M3. Synchronous zero-copy interop and an allocation-free frame builder (2026-11-29, `5499896`).
  - `FrameExports` (`[JSExport]`): the executor calls `Frame` and reads the packet in place through a pinned view;
    frames that must await something answer -1 and take the asynchronous path, which is also what Blazor Server uses.
  - `FrameBuilder` reuses lists, pooled items and the packet buffer, and looks slots up by reference identity. The
    2,000-tree forest went from 1,291,408 to 881 bytes allocated per frame; `FrameAllocationTests` fails above 4 KiB.
  - Effect measured on the integrated GPU: see [Real GPU](#real-gpu-2026-11-29). Small scenes gained 0.3 to 1.0 ms
    per frame; the forest did not change with AOT, because its cost is the per-node work, not interop or allocation.
- [x] M5. Single definition for the globals layout (2026-11-29, `2da0eff`): `GlobalsLayout` holds the field table; the
  WGSL struct and the C# offsets are derived from it and array sizes follow `MaxLights`, `MaxCascades` and
  `MaxPointShadows`. No literal offset is left in `FrameBuilder`. 3 tests in `GlobalsLayoutTests`; visual regression
  unchanged (mean difference 0.00 in the five scenarios).
- [x] M6. Versioning (decided 2026-11-29): no change. The maintainer chose to keep `1.0.<run number>` published on
  every push to `main`, without prereleases, so consumers that float on `1.*` keep receiving every build. The
  consequence is accepted: the public API may still change between 1.0.x builds, and breaking changes are announced
  in the commit message.
- [x] M8. Positioning (2026-11-29, `2da0eff`): the README presents a Blazor visualisation component, states what it is
  not, documents picking and live scenes, and reports the full Render Fidelity mean (-16.85 dB over 85 scenarios)
  next to Babylon.js, model-viewer, the glTF Sample Viewer and Filament instead of one favourable model.
- [x] M10. Compressed assets.
  - [x] `EXT_meshopt_compression` decoded in C# (2026-11-29, `2c89ee4`): `MeshoptDecoder` (attributes, triangles,
    index sequences; octahedral, quaternion and exponential filters), wired into the glTF reader. Written from the
    bitstream in the extension specification, bounds checked. Files from gltfpack 1.3.0 (`-c` and `-cc`) match the
    uncompressed reference: positions, UVs and weights exactly, octahedral normals within 0.02, animation keys
    within 0.0003 relative. Checked on an own sphere (committed fixture) and locally on DamagedHelmet, Fox, BrainStem
    and AnimatedMorphCube. 6 tests plus the model comparison in `MeshoptTests`.
  - [x] KTX2 / Basis Universal textures (2026-11-29; the maintainer accepted shipping the third-party transcoder).
    The executor loads the Basis transcoder (release `v2_50`, Apache-2.0) only when a KTX2 texture appears and
    transcodes to the first format of the C# table that the device has (BC7, ASTC 4x4, ETC2), or to RGBA8. The binary
    is not committed: restore downloads it from the pinned commit and verifies its SHA-256; the package carries
    `THIRD-PARTY-NOTICES.md`. A texture that cannot be created is drawn white with the reason in the console instead
    of failing the load.
    - Clean checkout: `dotnet pack` produced a package with `staticwebassets/basis/basis_transcoder.{js,wasm}` (1.06 MB)
      and the notice.
    - Browser, StainedGlassLamp (`glTF-KTX-BasisU`, 18 textures): 18 BC7 textures on the integrated GPU and on
      SwiftShader, 0 console errors; against the PNG version of the same model the mean difference is 0.23 of 255 with
      0.09% of pixels off by more than 24. With compressed formats withheld the RGBA8 path gives the same 0.23. Models
      without KTX2 never request the transcoder.
    - Limits: transcoding runs on the main thread during loading; cube and array KTX2 files are not handled.
  - Not covered: `KHR_meshopt_compression` (codec version 1) and Draco.
- [ ] M9. Close the DamagedHelmet gap, then register as a renderer in the Khronos glTF Render Fidelity project.
  - [x] DamagedHelmet gap closed (2026-11-30): -13.37 to -15.54 dB, inside the band of Babylon.js, model-viewer, the
    Sample Viewer and Filament (-15.14 to -16.26). Root causes: tangents derived from screen derivatives (the reader
    now computes them), SH9 diffuse irradiance (now the roughness-1 prefiltered mip) and the sRGB encode where the
    harness uses ACES with a 2.2 power (`ToneMapping.AcesGamma22`). Suite mean -17.56 to -18.45 dB over 86 scenarios,
    ahead of every other renderer's mean (Filament -18.22). Details in [FIDELITY-RESULTS.md](../FIDELITY-RESULTS.md).
  - [ ] Registration: Khronos glTF-Render-Fidelity-Generator PR #6 is open, with these goldens. Still pending;
    tracked in [PLAN-GRAPHICS.md](../PLAN-GRAPHICS.md#pending).
- [x] M7. Babylon.js backend removed (2026-11-29, `e3d3072`; the maintainer chose removal now). The bar was reach,
  not features: the WebGPU renderer already drew more, and no consumer referenced the package (Ultima does not use
  `Sufficit.Graphics` yet). `Sufficit.Graphics.Babylon`, the viewer fallback and `renderer=babylon` are gone.
  - In its place: `WebGpuRenderer.ProbeAsync` and `WebGpuAvailability` (reason, message, hint), shown by
    `<WebGpuView>` or by the caller's `Unavailable` template. 2 tests in `WebGpuAvailabilityTests`. Browser without an
    adapter (headless Chrome, GPU disabled): the panel reads "WebGPU found no usable graphics adapter" with the
    Chrome-on-Linux flags as the hint, 0 page errors.
  - Deprecated on nuget.org (2026-11-29, all versions): reason "legacy and no longer maintained", alternative
    `Sufficit.Graphics.WebGpu`, with a message pointing to `<WebGpuView>`. Checked on the public pages of the latest
    version and of 1.0.5.
- [x] M11. Benchmark budgets (2026-11-29, `10ce572`): `FrameBenchmarkTests.ForestFrame` fails when the 2,000-tree
  forest needs more than 2 draws, re-sends objects on a quiet frame, exceeds 800 KiB on the first packet (706) or
  24 KiB on a quiet one (19). The time ceiling (250 ms) is deliberately loose: shared runners and a saturated
  development machine make a tight one flaky, so the deterministic budgets carry the weight.
- [x] M4. Passes as data (2026-11-30). The packet ends with a pass graph (`PassGraph`, header words 39 entries and
  40 words per entry; the header grew to 41 words): one 18-word entry per step in submission order, decided in C#.
  - Entry: 0 operation, 1 pass kind (`RenderPassKind`, for timing and labels), 2 to 4 colour target (none, scene HDR
    through MSAA, mirror, tint layer), its layer and flags (load, clear to white, discard the multisampled colour after
    the resolve), 5 to 8 depth target (scene, mirror, a cascade, spot or point-light layer), layer, flags (load,
    read-only, discard) and clear value, 9 group 0 role (scene, shadow stand-ins, mirror), 10 and 11 group 2 role
    (shadow matrix, tint entry) and the shadow pass slot of its dynamic offsets, 12 pipeline table (scene, mirror,
    cascade shadow, local shadow, tint), 13 to 15 draw list (main, shadow, mirror, tint) with first draw and count,
    16 extras (water before the draws, rain after them), 17 argument (bloom mips).
  - Operations: `DrawPass` is generic in both executors (`graphPass` in JS, `GraphPass` natively): every shadow,
    tint, mirror, opaque and transparent pass now runs through it, and the hard-coded pass sequence in `execute()` and
    `NativeExecutor.Execute` is gone (`runGraph`/`RunGraph`). The opaque-scene copy (with the mip chain in the browser),
    the tint copy, the bloom chain and the output composite are named operations (`CopyScene`, `CopyTint`, `Bloom`,
    `Output`), placed and ordered by the graph but still executed by their own code.
  - Coverage and what remains: a new pass that draws a slice of an existing draw list into existing targets with an
    existing pipeline table needs no executor code. A new full-screen effect or a new render target still needs one: the
    next step is to describe attachments as a table of textures (format, size ratio, mips) and full-screen steps as
    (module, entry point, bindings), which would turn bloom and the output into data too.
  - Evidence: the packet sections before the graph are byte-identical to the M13 goldens for all 69 frames (checked by
    stripping the graph and the two header words; the goldens were then regenerated for the new section). Native
    renders of forest, night, lake, glass (rain 0.3), DamagedHelmet and DispersionTest on the AMD GPU are byte-identical
    PNGs before and after. `PassGraphTests` (2) checks order, slices, flags and clear values. Unit tier Debug and
    Release, GPU tier on lavapipe Debug and Release (with the DamagedHelmet parity test), visual regression 12 of 12 at
    mean 0.00 with the goldens unchanged and no validation warnings. The lake (mirror, water, rain) is not a visual
    scenario because its waves move; in the browser it drew the same 44 draws without warnings, and its native render
    was byte-identical.
  - C# time per frame (Release, median of 6 alternating runs, machine load about 27): forest 2.22 before M13 and 2.35
    after M4 ms, 10,000 nodes 2.19 and 2.12, 10,000 instances 1.10 and 1.05; steady frames still allocate 0 bytes.
- [x] M13. `FrameBuilder` split by responsibility (2026-11-30). The partial class became an orchestrator
  (`FrameBuilder.cs`: frame order, packet layout and header) over internal types that each own their state:
  `FrameScene` (mirroring, identity hash, flattening, world matrices, visibility), `PartTable` and `ObjectSlots`
  (draw items, persistent slots, object entries; `DrawItem`, `ObjectSlotKey`), `PartCollector` (posing, joints, wind),
  `DrawBatcher` (culling, instanced batching, blended sort), `FrameLights` (lights, clusters), `GlobalsWriter`,
  `CascadeShadows`, `SpotShadowPlanner`, `PointShadowPlanner`, `ShadowPasses` (pass order and caster batches),
  `TintPasses`, `ShadowResidency`/`ShadowTarget`, `WaterPasses`/`MirrorPass` and `PacketWords`. Pure refactor.
  - Packet goldens first (`99e0025`): `PacketGoldenTests` pins the SHA-256 of 69 frames in 16 scenarios (forest,
    night, lake, calm lake, glass with and without tint, 80 lights with 4 point and 8 spot shadows, live edits with a
    highlight and a hidden node, `TestScenes.Everything` with cascades, toggled shadow settings and no shadows, the box
    with the fidelity preset, IBL and GPU timing, variants, 300 instances edited and replaced, 300 nodes, skinning and
    morphing; a full packet after deltas in each). The split reproduces all 69 byte for byte, Debug and Release.
  - Allocation: steady frames went from 336 to 0 bytes (the cascade arrays are reused; `FrameAllocationTests`,
    `InstancingBenchmarkTests`).
  - C# time per frame, Release, median of 8 alternating runs on the shared development machine (before, after):
    2,000-tree forest 1.92, 2.02 ms; 10,000 trees as nodes still 2.82, 2.38 and orbiting 1.79, 1.73 ms; as instances
    still 1.09, 1.04 and orbiting 1.07, 1.04 ms. A first cut was 25 to 55% slower: `AggressiveOptimization` on the
    per-pass caster loop disabled dynamic PGO there; the attribute stays only where the old code had it.
  - Tests: unit tier Debug and Release, GPU tier on lavapipe Debug and Release (with the DamagedHelmet parity test),
    visual regression 12 of 12 scenarios at mean 0.00 (SwiftShader, goldens unchanged).
- [x] M12. Research updated (2026-11-29, `2da0eff`): [RESEARCH-SIMILAR-PROJECTS.md](../RESEARCH-SIMILAR-PROJECTS.md) now
  lists KNI, Unity 6.6 and Godot, records that WgpuSharp presents itself as an engine, settles Stride (no working
  WebAssembly target) and Godot 4 (no C# web export), and marks the opportunities that left the queue. Multithreaded
  WebAssembly in .NET 10 stays unsettled; the renderer does not depend on it.

## Real GPU (2026-11-29)

Machine: the maintainer's desktop, AMD Granite Ridge integrated graphics (adapter reported as `amd rdna-2`), headless
Chrome with `--enable-features=Vulkan --use-angle=vulkan`, 1280x720, `tools/bench/gpu-bench.mjs`. Frames per second
stop at the 60 Hz refresh rate; the C# and JS columns are the informative ones.

WebAssembly AOT build, before (`c484c81`) and after M2, M3 and M14 (`5499896`):

| Scenario | fps | Draws | Instances | C# ms before | C# ms after | JS ms |
|---|---|---|---|---|---|---|
| forest (2,000 trees) | 60 | 3 | 4,001 | 4.8 | 4.8 | 0.3 |
| forest with wind | 60 | 3 | 4,001 | 4.4 | 4.9 | 0.2 |
| lake | 60 | 30 | 24 | 0.4 | 0.1 | 0.2 |
| night | 23 to 25 | 37 | 59 | 0.7 | 0.4 | 0.3 |
| live (scene edited every 250 ms) | 60 | 53 | 14 | n/a | 0.2 | 0.3 |
| DamagedHelmet | 60 | 5 | 2 | 0.2 | 0.2 | 0.4 |

Interpreted build (no AOT), same commits: forest 16.9 to 14.9 ms, lake 1.3 to 0.3 ms, DamagedHelmet 0.9 to 0.3 ms,
live 1.1 to 0.6 ms.

What the numbers say:

- The renderer holds 60 fps on an integrated GPU in every scenario except `night`.
- `night` is limited by the GPU, not by C# (0.4 ms): 23 to 25 fps with volumetric fog, a spot shadow and point-light
  cube shadows at 1280x720. With the effects frozen, the fix is a quality setting for integrated GPUs (lower
  volumetric steps and point-shadow resolution), not new features. Open item.
- The forest costs 4.8 ms of C# for 4,000 nodes with AOT and about 15 ms interpreted: applications with thousands of
  moving nodes need the AOT build. The remaining cost is per-node work (world matrices, bounds, slot comparison,
  sorting, six shadow passes), which is where a future optimisation should look.
- The frame rate shown by the viewer counted animation ticks instead of drawn frames; fixed in `17dbe5c`.
- With the frame rate limit removed the scenarios other than `night` ran at 81 to 130 fps, but that run shared the
  machine with other work, so those figures are indicative only.

A later run on this machine was discarded because the load average was above 150 (another job was rendering in
parallel).

### Integrated GPU again, after clustered lighting (2026-11-29, evening)

Same desktop, interpreted build of `ea70c79`, `--use-vulkan=native`. With the 60 Hz limit every scenario now holds 60
fps, `night` included (it was 23 to 25 before the light and shadow work of `b119375`). The one heavy case left is the
new `lights` demo with 260 moving lights: 18 fps, bound by the GPU (67 ms waiting in JS, 4.4 ms of C#).

Where `night` spends its time, without the frame limit (viewer cost options, one change at a time): 56 fps as is, 58
without point and spot shadows, 62 without ambient occlusion, 55 without MSAA, **127 without fog**. Volumetric fog is
the cost; shadows, bloom and MSAA are not. A quality preset for integrated GPUs is therefore not worth building now:
the only lever that matters is the fog's step count, and the effect is frozen.

### Discrete GPU: NVIDIA RTX 3050

Machine: `castrum-cloud` (Ryzen 9 5950X, RTX 3050 6 GB, driver 615.71.10), in a temporary unprivileged LXC container
(CT 3299, Ubuntu 24.04) that received the GPU device nodes and a copy of the host's NVIDIA libraries. Headless Chrome
158, adapter reported as `nvidia ampere`, WebAssembly AOT build of `a6c2ed0`, 1280x720. The GPU was shared with the
production Whisper service, which was idle during the runs.

| Scenario | fps at 60 Hz | fps without the limit | Draws | C# ms | JS ms |
|---|---|---|---|---|---|
| forest (2,000 trees) | 60 | 163 | 3 | 5.9 | 0.2 |
| forest with wind | 60 | 160 | 3 | 5.9 | 0.1 |
| lake | 60 | 502 | 30 | 0.1 | 0.8 |
| night | 60 | 164 | 41 | 0.2 | 15.6 (waiting for the GPU) |
| lights, 104 and 260 moving lights | 60 | 548 and 499 | 49 | 0.1 | 1.0 |
| live (scene edited every 250 ms) | 60 | 339 | 53 | 0.1 | 1.0 |
| DamagedHelmet | 60 | 289 | 5 | 0.1 | 1.2 |

- Every scenario holds 60 fps, including `night`, which the integrated GPU could not (23 to 25 fps). Without the limit
  `night` runs at 164 fps, so the fog and shadow cost is a GPU matter and a discrete card absorbs it.
- The forest is limited by C# (5.9 ms per frame, 163 fps), not by the GPU: the same per-node cost seen on the desktop.
- Picking works on both adapters (same node and distance).
- KTX2: StainedGlassLamp loads with 19 BC7 textures and no console errors.
- Image check: frames copied from the canvas texture on the GPU (`tools/bench/gpu-capture.mjs`) differ from the
  SwiftShader goldens by a mean of 1.17 (forest), 1.23 (night) and 1.37 (DamagedHelmet) levels of 255, with about 1% of
  pixels off by more than 24. The integrated AMD GPU gives the same figures (1.19, 1.21, 1.34), so the renderer draws
  the same image on the three adapters; most of that small difference is a one-row offset between the two capture
  methods.

Two things learned about headless Chrome, now in `AGENTS.md` and in the tools:

- Without `--use-vulkan=native` Chrome composites on the NVIDIA GPU but gives WebGPU the SwiftShader adapter. The first
  run on this machine measured SwiftShader by mistake and was discarded.
- On this server the page screenshot of a WebGPU canvas is black (no DRM render node for the NVIDIA driver), although
  the GPU draws correctly: a clear to red reads back as red from a GPU buffer and as black from a canvas copy. Frames
  must be captured on the GPU there.

The container is stopped and stays available for another run; the maintainer decided to delete it after one day
without use (from 2026-12-01). How to start, run and delete it is in `sufficit-servers/castrum-graphics-gpu-test/config.json`.
The host was not changed.

## Per-node cost of the frame builder (2026-11-29)

The forest (2,000 trees, 4,000 parts) was bound by C#: 5.9 ms per frame with AOT even on the discrete GPU. Timing each
phase (JIT, 300 frames) showed where it went: collection 36%, object entries 22%, shadow cascades 24%, structure check
7%. Every frame repeated work that only changes with the structure: dictionary lookups for each part's pipeline (keyed
by a tuple with a string), mesh, material, slot and morph offset, a walk up the parents for visibility and for the
plant root, a node-name comparison for shadow casting, a sort of all parts per cascade, and a rebuilt and compared
44-word entry for every part, moved or not.

Changes (`c27bc75`, merge fixed in `22386a0`; `FrameBuilder.Parts.cs`): a part table rebuilt only on structure changes
and material edits, already in batch order for the opaque pass and in shadow-batch order for the shadow passes (no
per-frame sort); visibility per node computed with the world matrices; and entries skipped for rigid parts whose node
did not move and whose wind did not change. 4 tests in `WebGpuPartTableTests` (a parent move resends its children, a
wind change is sent without movement, a hidden node returns without a resend, a full frame resends everything, packets
stay deterministic).

| Measure | Before | After |
|---|---|---|
| Phases, JIT, 2,000 trees | 2.34 ms | 1.10 ms |
| `FrameBenchmarkTests.ForestFrame`, Release | 4.4 ms | 1.5 ms |
| Browser, interpreted WebAssembly, integrated GPU | 14.7 ms | 8.1 ms |

Visual regression unchanged (mean difference 0.00 on all eight scenarios, including the glass shadows added the same
evening); 490 tests pass in Debug and Release. The AOT build was not re-measured. What remains per frame is the
structure check (a hash over every node), the frustum tests of the shadow cascades and the batch runs.

Incident: `c27bc75` reached `main` with conflict markers in `FrameBuilder.cs` (a stash was popped over a concurrent
commit and the result was committed without a build). CI failed on it; `22386a0` resolved the merge 6 minutes later.
Lesson kept in the maintainer's notes: rebase committed work, never pop a stash over a pull, and build before every push.

## First consumer: Ultima's model preview (2026-11-29)

Ultima (`sufficit-game-ultima`) uses the library in two places: `Sufficit.Graphics.Physics` for player balance, and the
renderer for its `/graphics/` model preview, which is the visualisation use case this plan targets. The preview now
lists every catalog asset, shows each model's parts, triangles, materials, textures and the drawing adapter, and
identifies the part under a click (picking) by highlighting an emissive copy of its material (live scene edit).
Another work stream added a light-direction indicator and wind, water and rain on the same page.

What the consumer asked of the library:

- `Material.Clone()` (`125229d`, package 1.0.52): a part's material is often shared, so highlighting one part needs an
  independent copy. Added with a test before the preview used it.
- A part is a primitive, not a node: the catalog models have one mesh split by material (trunk and leaves), so
  `RayHit.Primitive` is what a viewer must use to name and highlight what was clicked.

Evidence: Ultima `88dbbac`; browser scenario `model-preview` on the integrated GPU: 9 models, the click identified
`Pine_4 (material Leaves_Pine)` at 15.84 m, a model change replaced the facts and cleared the selection, no errors.
Ultima's activity record: `docs/activities/202611292114-model-preview-inspector.md` in that repository.

## Decisions

- 2026-11-29, maintainer: the Babylon.js backend will not be kept once WebGPU coverage is enough (M7).
- 2026-11-29, maintainer: the target is a visualisation component, not a game engine (see Scope).
- 2026-11-29, maintainer: remove the Babylon.js backend now and show a message when WebGPU is missing (M7).
- 2026-11-29, maintainer: ship the Basis Universal transcoder with the WebGPU package, loaded on demand, downloaded at
  build time from a pinned commit with a verified hash, with a licence notice (M10).
- 2026-11-29, maintainer: no prereleases; packages stay on `1.0.<run number>`, published on every push (M6).

## Decisions pending from the maintainer

None open.

## Sources

- [WgpuSharp](https://www.nuget.org/packages/WgpuSharp)
- [WebGPUSharp 0.5.8](https://www.nuget.org/packages/WebGPUSharp/0.5.8)
- [SpawnDev.ILGPU.WebGPU](https://www.nuget.org/packages/SpawnDev.ILGPU.WebGPU)
- [Ab4d.SharpEngine blog](https://blog.ab4d.com/category/SharpEngine.aspx)
- [Uno Platform on WebAssembly (Visual Studio Magazine)](https://visualstudiomagazine.com/articles/2025/02/04/uno-platform-wants-microsoft-to-improve-webassembly.aspx)
- [Microsoft.NET.WebAssembly.Threading](https://www.nuget.org/packages/Microsoft.NET.WebAssembly.Threading)
- [Threads support in Blazor WebAssembly](https://www.github.com/dotnet/aspnetcore/discussions/22885)
