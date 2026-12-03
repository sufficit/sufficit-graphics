# Plan: Sufficit.Graphics

Goal: a C# 3D graphics library, in the spirit of Babylon.js, where the scene, assets, animation and physics live in
.NET and the GPU work is replayed by thin executors. Published as a separate MIT repository so it can be shared
publicly.

Scope:

- 2026-11-29: a **Blazor PBR visualisation component** (product viewers, configurators, digital twins, 3D dashboards),
  not a game engine. A feature enters this repository only if a visualiser would also use it; game rules and game-only
  needs (ragdolls, stepping, retargeting) live in Ultima or in a separate package. Rain, water, wind and volumetric fog
  are frozen. There is one renderer (WebGPU); the Babylon.js backend was removed. See the
  [market evaluation](activities/202611301442-market-evaluation.md#scope-decided-2026-11-29).
- Revised 2026-11-30: [Ultima](https://github.com/sufficit/sufficit-game-ultima) draws the game with this renderer
  ([Ultima's renderer plan](https://github.com/sufficit/sufficit-game-ultima/blob/main/docs/PLAN-GRAPHICS-RENDERER.md)).
  Capabilities a viewer would also use (skinning, instancing, terrain, picking, shadows, sky, readback, a worker host)
  come here through this repository's own checkpoints; game rules stay in Ultima. Checkpoints C27 to C34 and the worker
  host came from that revision.

Every checkpoint so far (C1 to C34, M1 to M14, worker hosting 1 to 5) is done and recorded in
[activities](#index). What remains is in [Pending](#pending).

## Packages

| Package | Scope |
|---|---|
| `Sufficit.Graphics` | Scene graph, transforms, meshes and `MeshBuilder`, PBR materials, textures and raw images, cameras, lights, skins, animation sampling, bounds, picking (`Scene.Raycast`), weather and water, and `Sufficit.Graphics.Effects` (foliage response). Pure C#, no GPU dependency. |
| `Sufficit.Graphics.Formats.Gltf` | glTF 2.0 / GLB reader and GLB writer: KHR material extensions, variants, meshopt, KTX2 references, GPU instancing. |
| `Sufficit.Graphics.Formats.Gltf.Draco` | `KHR_draco_mesh_compression` decoder: pure C# port of the Draco decoder (Apache-2.0), plugged in through `GltfReadOptions.DracoDecoder`. |
| `Sufficit.Graphics.Formats.Blender` | FBX and USD to GLB through a local Blender in background mode (desktop and server). |
| `Sufficit.Graphics.Formats.Obj` | Wavefront OBJ + MTL reader. |
| `Sufficit.Graphics.Physics` | Segment mass model, centre of mass, damped pendulums, inverted-pendulum balance with event-driven profiles. |
| `Sufficit.Graphics.WebGpu` | `<WebGpuView>`, `WebGpuRenderer`, the frame builder and WGSL in C#, the JavaScript executor, the procedural sky, the worker host, diagnostics and the scene inspector. |
| `Sufficit.Graphics.WebGpu.Native` | `NativeRenderer`: the same packet replayed through Dawn (Vulkan, Metal, Direct3D 12), offscreen or into a window. |
| `Sufficit.Graphics.WebGpu.Native.Ktx2` | KTX2 / Basis Universal for the native renderer (the upstream transcoder built for WASI, run in Wasmtime). |
| `Sufficit.Graphics.Cli` | .NET tool `sufficit-graphics`: `inspect`, `convert`, `render`, `replay`, `shaders`. |

`Sufficit.Graphics.Babylon` was published up to 1.0.x and removed on 2026-11-29 (M7).

## Architecture

The rules are enforced in [AGENTS.md](../AGENTS.md); this is the summary.

- **C# decides, JavaScript executes.** WGSL sources, culling, batching, sorting, cascades, light and shadow matrices,
  light clusters, environment and sky preparation, and the packet layout are C#. An executor only creates GPU objects
  by id and replays the frame packet.
- **Two executors, one packet.** The browser executor (`wwwroot/sufficit-graphics-webgpu*.js`) and the native one
  (`NativeExecutor*.cs`, WebGPUSharp over Dawn) are ported function by function and change in the same commit. The
  browser executor runs on a DOM canvas (Blazor, `ExecutorChannel` over `IJSObjectReference`) or in a worker on an
  `OffscreenCanvas` (`WorkerExecutorChannel`, JSImport/JSExport, no Blazor).
- **The frame packet.** Self-describing header (every section size and flag), globals from `GlobalsLayout`, persistent
  object slots sent as deltas, draws and shadow draws, light and cluster sections sent on change, and a pass graph
  (`PassGraph`) the executors walk without a hard-coded pass sequence. On WebAssembly the packet is read in place and
  frames are synchronous; steady frames allocate nothing. `PacketGoldenTests` pin it byte for byte.
- **Feature bits.** Every optional path of the scene shader sits behind a `ShaderFeatures` bit (material bits in the
  pipeline key, scene bits in a header word); pipelines are compiled per variant, new variants in the background.
- **Quality decisions.** `RenderQualityDecision` turns the options and the adapter's facts into one `RenderQuality`
  (device class, half precision, dynamic resolution, ambient occlusion, local shadows, light limit, sky, terrain and
  shadow update policies, GPU culling); `MobileQuality` holds the mobile defaults, each one overridable.
- **Conventions.** glTF 2.0 is the reference format; right-handed, +Y up, metres; `System.Numerics` row vectors.

## Decisions

- 2026-11-28: glTF 2.0 is the interchange format of reference. Other formats convert into the same scene model.
- 2026-11-28: `System.Numerics` types and conventions (row vectors, `Matrix4x4.M41..M43` translation). glTF
  column-major arrays map element-by-element to `Matrix4x4` fields.
- 2026-11-28: right-handed, +Y up, metres, like glTF. (The removed Babylon backend enabled `useRightHandedSystem`.)
- 2026-11-28: default gravity 9.8 m/s², configurable per simulation.
- 2026-11-29 (C14): FBX and USD are not parsed in the browser: the Autodesk SDK is proprietary, Assimp is native code,
  and USD needs composition. Both go through offline conversion with Blender to GLB.
- 2026-11-29 (C17, M10): compressed glTF is decoded in C# so that it also works in WebAssembly. Draco is a port of the
  reference decoder; meshopt is decoded in C#; KTX2 is transcoded by the Basis Universal transcoder.
- 2026-11-29, maintainer: the target is a visualisation component, not a game engine (scope above; revised 2026-11-30).
- 2026-11-29, maintainer (M7): the Babylon.js backend is not kept; it was removed at once, and a browser without
  WebGPU gets a message (`WebGpuAvailability`) instead of a second backend.
- 2026-11-29, maintainer (M10): ship the Basis Universal transcoder with the WebGPU package, loaded on demand,
  downloaded at build time from a pinned commit with a verified hash, with a licence notice.
- 2026-11-29, maintainer (M6): no prereleases; packages stay on `1.0.<run number>`, published on every push.
- 2026-11-29 (C13c): the desktop backend replays the browser packet through WebGPUSharp over Dawn, not a second
  renderer. `FrameBuilder`, `GpuResources`, the WGSL and the IBL preparation are shared, and the native executor is a
  port of the JS one, kept in step with it (AGENTS.md). The native project reads WebGpu internals through
  `InternalsVisibleTo`; extracting a browser-free core assembly can wait until a third executor exists.
- 2026-11-29 (C13c5): windows come from the application. The packages take platform handles (`NativeWindowHandle`)
  and depend on no windowing library; the sample uses SDL3 through `ppy.SDL3-CS` (MIT, maintained by the osu! team,
  natives in the package, `SDL_Metal_GetLayer` covers macOS). Silk.NET.Windowing 2.23 was the alternative; its 2.x line
  is in maintenance while 3.0 is rewritten, and it would still need Objective-C calls for the Metal layer.
- 2026-11-29, maintainer (C15k): clustered lighting, measured before it went in (260 lights on the integrated GPU:
  26 to 28 fps clustered, 5 fps looping over every light). Render bundles wait for a measurement that asks for them.
- 2026-11-30, maintainer: Windows and macOS CI jobs do not gate publishing; they are stabilised gradually.
- 2026-11-30, maintainer: Ultima draws the game with this renderer (scope revision above), and the renderer must be able
  to run in a dedicated worker driven by a .NET runtime without Blazor (worker hosting).

## Pending

### (a) Khronos Render Fidelity listing (external wait)

The last open part of C15 (R7) and M9. On the 2026-11-30 generator revision, the suite mean was −18.45 dB over 86 scenarios.
The renderer columns cover different scenario sets ([FIDELITY-RESULTS.md](FIDELITY-RESULTS.md)). Registration depends on
[KhronosGroup/glTF-Render-Fidelity-Generator#6](https://github.com/KhronosGroup/glTF-Render-Fidelity-Generator/pull/6)
(open, CLA check passed). The [WebP refresh](activities/202612022018-khronos-generator-refresh.md) is on the PR branch, and GitHub reports it can merge. Once Khronos merges the PR, add the renderer to the website's `engines.json`.

### (b) Ultima consumes the library (Ultima's session)

Tracked in [Ultima's renderer plan](https://github.com/sufficit/sufficit-game-ultima/blob/main/docs/PLAN-GRAPHICS-RENDERER.md);
this repository only answers what it reports.

Worker hosting checkpoint 5 is complete on Ultima's deployed Graphics route
([runtime verification](activities/202612021321-worker-hosting.md#checkpoint-5-ultima-uses-the-published-host)).
Both consumer projects subsequently shipped 1.0.123 ([deployed module verification and mobile measurements](activities/202612022012-ultima-output-on-galaxy-a51.md)).

- Replacements listed in [examples/GAME-INTEGRATION.md](examples/GAME-INTEGRATION.md): raw texel images
  (`Image.FromPixels`/`SetPixels`) instead of PNG encoding per chunk, `ReadPixelsAsync`/`PostPixelsAsync` instead of page
  screenshots, remaining shape substitutions, height maps through `NormalMaps`, and glTF light units.

### (c) Known limitations and follow-ups (unscheduled backlog)

Recorded as "Limitations" or "Not done" in the checkpoint records; none is scheduled. Each one is taken up only when a
measurement or a consumer asks for it.

- [Full-resolution fog sampling](activities/202612022244-full-resolution-fog-steps.md) defaults to 32 steps. The renderer and mobile profile support explicit 16- and 8-step settings.
- [Froxel fog on the Galaxy A51](activities/202612022323-froxel-fog-on-a51.md) compares a camera-aligned volume with full-resolution ray marching, including narrow beams and moving lights.
- Output on mobile: the [A51 game measurement](activities/202612022012-ultima-output-on-galaxy-a51.md) isolated the fog cost. Directional scattering is evaluated once per ray. A [half-resolution fog experiment](activities/202612022220-half-resolution-fog-on-a51.md) reduced total GPU time on Mali, with localized temporal errors at higher fog density. [Selective full-resolution rays at depth edges](activities/202612022220-half-resolution-fog-on-a51.md#recomputing-the-full-ray-at-depth-discontinuities) cost more and increased the aggregate dense-fog jump count.
- Worker: `inspector=1` is main-thread only (the scene graph stays in the worker); downloads and annotations need a
  page. See [worker hosting](activities/202612021321-worker-hosting.md) and the
  [Galaxy A51 forest comparison](activities/202612021454-worker-and-shadow-measurements.md).
- Shadows (C32): a [native static/dynamic prototype](activities/202612021454-worker-and-shadow-measurements.md)
  reduced GPU time with a fixed camera but cost more with changing projections. Revisit selective caching for a
  consumer with stable projections and many static casters. Remaining limits: no per-cascade caster culling by
  projected size or per-cascade lists for GPU-culled sets. A waiting far cascade shows casters up to 1, 3 or 7 frames
  late; a fast camera gains nothing; GPU-culled sets ignore `Node.ShadowMesh`; skinned casters count as animated while
  they stand still.
- Moving sun on mobile (C33): the [A51 follow-up](activities/202612021643-moving-sun-on-a51.md) measured
  13.8–14.9 ms of GPU prefiltering per environment update. Holding the environment stabilized frame pacing with
  cascades active. Holding cascade projections saved 0.06–0.13 ms of median frame GPU time in the 20-tree forest.
  A four-frame GGX prototype matched every specular texel and improved p99 in three of four blocks, with 43–51 ms
  extra delay before binding the map in the slower blocks. Revisit for a consumer that accepts the delay. GPU sky
  generation and cross-fading remain possible follow-ups.
- Sky (C27): the IBL and the background lag the analytic sun; the 256 x 128 map softens the sky near the sun; clouds,
  aerial perspective on distant geometry and other altitudes are not modelled; the GPU prefilter runs in one frame.
- Crowds (C28): palettes are resent whole every frame; no blending between clips in a crowd; animated casters redraw the
  cascades every frame.
- GPU culling (C29): a moving GPU-culled node uploads all its instance records again; reflections (water) do not draw
  GPU-culled sets; instance counts drawn are known only on the GPU; captures with sets need `indirect-first-instance`.
- Terrain (C30, C31): `GltfWriter` ignores `Material.Terrain` (no glTF round trip); four layers per draw; unused layers
  still bind and sample white textures; layer rotations do not turn the tangent frame; the albedo maps share one
  sampler; the terrain quality is fixed for the renderer's lifetime.
- Readback and images (C34): readback is not recorded in captures; an image that changes size needs a new `Image`.
- Earlier checkpoints keep their own "Limitations" notes in their activities (for example C19 occlusion ignores morph
  targets and skins, C21/C22 first frames of a new shader variant, C23/C24/C26 dynamic resolution heuristics, C25
  conservative shadow caching).

### (d) Upstream

- WebGPUSharp: [EmilSV/WebGPUSharp#2](https://github.com/EmilSV/WebGPUSharp/issues/2) (uncaptured-error and device-lost
  callbacks never invoked) and [#3](https://github.com/EmilSV/WebGPUSharp/issues/3) (mapped-range units) were still open on 2026-12-02. The latest NuGet version was 0.5.8, already in use. Move to
  a released fix when one exists ([upstream/webgpusharp-uncaptured-error.md](upstream/webgpusharp-uncaptured-error.md)).
- .NET: a minimal reproduction for dotnet/runtime of the on-stack-replacement crash worked around in C15b (recorded in
  [renderer roadmap and fidelity](activities/202611301301-renderer-roadmap-and-fidelity.md)) remains pending. On 2026-12-02 the existing workaround passed all 11 Release instancing, forest benchmark and culling checks on CoreCLR 10.0.10 x64.

## Index

Activities (completed work, with evidence, validations and delivery references):

| Activity | Contents |
|---|---|
| [Foundations, formats and the native executor](activities/202611301355-foundations-and-formats.md) | C1 to C14, C16, C17: repository, scene model, readers, physics, CI and NuGet, first WebGPU renderer, desktop executor, FBX/USD, Draco, nature effects; the first evidence (2026-11-28 onwards) |
| [Khronos generator refresh](activities/202612022018-khronos-generator-refresh.md) | WebP migration, PR 6 update and public LFS verification |
| [Renderer roadmap and fidelity](activities/202611301301-renderer-roadmap-and-fidelity.md) | C15a to C15l (R1 to R7): IBL and HDR, culling and instancing, delta packets and AOT, KHR materials, shadows, image quality, visual regression, Render Fidelity |
| [Market evaluation](activities/202611301442-market-evaluation.md) | M1 to M14: scores, market, findings, scope decision, real-GPU numbers, live scenes, picking, synchronous frames, compressed assets, Babylon removal, pass graph, frame builder split |
| [Telemetry, configurator, viewer gaps](activities/202611301342-telemetry-configurator-viewer-gaps.md) | C18 to C20: diagnostics, GPU timing, captures, inspector, hot reload, variants and annotations, GPU instancing, diffuse transmission |
| [Selective fog sampling for spotlights](activities/202612031236-hybrid-spot-fog.md) | Full-resolution beam sampling over a coarse fog volume |
| [Radial spacing around a spotlight](activities/202612031214-fog-radial-spacing.md) | Depth plane placement and camera-orbit quality |
| [Isolating fog shadow instability](activities/202612031145-fog-shadow-isolation.md) | Controlled desktop orbit with shadow visibility, radial integration and tile-size comparisons |
| [Froxel fog on the Galaxy A51](activities/202612022323-froxel-fog-on-a51.md) | Mobile GPU timing and shadowed-beam quality of a benchmark-only fog volume |
| [Culling timestamp readback](activities/202612022315-culling-timestamp-readback.md) | Native GPU test synchronizes with the asynchronous timing result |
| [Applied render scale events](activities/202612022259-applied-render-scale-events.md) | Effective scene and output dimensions on the page, worker and native renderer |
| [Full-resolution fog sampling](activities/202612022244-full-resolution-fog-steps.md) | Quality options, mobile GPU measurements, consecutive frames and shadowed beam test |
| [Half-resolution fog on the Galaxy A51](activities/202612022220-half-resolution-fog-on-a51.md) | Fixed and moving camera, full GPU timing and same-frame image comparisons |
| [Ultima output on the Galaxy A51](activities/202612022012-ultima-output-on-galaxy-a51.md) | Published game telemetry and the cost of the final pass |
| [Mobile GPU performance](activities/202612010100-mobile-performance.md) | C21 to C26: shader specialisation, ambient occlusion, mobile profile, dynamic resolution, half precision, local lights and shadow caching |
| [Sky, crowds, vegetation and terrain](activities/202612011039-sky-crowds-vegetation-terrain.md) | C27 to C31 |
| [Animated shadows, moving sun, readback and shapes](activities/202612020218-shadows-sun-readback-shapes.md) | C32 to C34 |
| [Worker hosting](activities/202612021321-worker-hosting.md) | Worker hosting checkpoints 1 to 5 |
| [Moving sunlight on the A51](activities/202612021643-moving-sun-on-a51.md) | C33 follow-up: sky generation, GGX filtering and cascade controls |
| [Worker and shadow measurements](activities/202612021454-worker-and-shadow-measurements.md) | Galaxy A51 forest comparison, static shadow cache prototype, worker packet lifetime |
| [Foliage response](activities/202611292153-foliage-response.md) | `Sufficit.Graphics.Effects.FoliageResponse` |

Other documents: [docs/README.md](README.md) (documentation index).
