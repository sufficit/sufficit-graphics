# Similar projects and improvement opportunities

Research date: 2026-11-28, revised 2026-11-29 (scope decision, KNI, Unity, WgpuSharp, Godot and Stride). Scope: .NET and web 3D libraries that overlap with Sufficit.Graphics.
The research looked at the scene model, asset formats, browser rendering from C#, and character
physics.

## Landscape

| Project | What it is | Overlap | What we can learn |
|---|---|---|---|
| [Babylon.js 9](https://blogs.windows.com/windowsdeveloper/2026/03/26/announcing-babylon-js-9-0) | Full web engine (TypeScript) | Our current backend | Clustered lighting, volumetric lighting, **animation retargeting**, Gaussian splats, floating origin, Frame Graph, Inspector v2. 9.26 focused on asset ingestion and USD ([gamedev.net](https://gamedev.net/news/topic/babylonjs/)). An FBX loader is being built upstream ([BabylonJS/Assets#149](https://github.com/BabylonJS/Assets/pull/149)). |
| [SharpGLTF](https://github.com/VPenades/SharpGLTF) | glTF 2.0 reader/writer for .NET ([NuGet](https://feed.nuget.org/packages/SharpGLTF.Toolkit)) | `Formats.Gltf` | Mature extension coverage (KHR material extensions, 3D Tiles metadata), a runtime layer for custom engines, and a toolkit for building meshes. Its README still calls the library "preview". |
| [Stride](https://www.libhunt.com/r/stride) | Open-source C# game engine with an editor and a Vulkan renderer | Scene and engine | A complete engine, but desktop-first: it has no working WebAssembly target ([Wavedash notes](https://docs.wavedash.com/engines/stride), pointing at stride3d/stride#70). Its thin documentation is a common complaint ([Slant](https://www.slant.co/versus/5145/5130/~stride_vs_urho3d)). |
| [Evergine](https://plainconcepts.com/evergine-first-release-2025) | Industrial C# engine with an experimental WebGPU/WASM template | Browser rendering from C# | Container-sized canvas, a JS↔C# serialization converters package, and WebGPU bindings over the Emscripten header ([NuGet](https://www.nuget.org/packages/evergine.bindings.webgpu)). |
| [Unity 6.6](https://alternativeto.net/news/2026/9/unity-6-6-adds-webgpu-build-analysis-and-coreclr-prep/) | Commercial C# engine; the web player runs on WebAssembly | Browser rendering from C# | WebGPU left experimental status in 6.6 (2026-09-01) but is off by default; WebGL 2 remains the default web API. A full engine and editor, not a component that lives inside a Blazor page. |
| [KNI](https://www.nuget.org/packages/nkast.Xna.Framework.Blazor) | MonoGame/XNA-compatible framework that runs on Blazor WebAssembly over WebGL | Browser rendering from C# | The most used C#-in-the-browser graphics stack on NuGet (14.5k downloads on 2026-11-29). An immediate-mode XNA API: no scene model, no glTF, no PBR. |
| [Godot 4 with C#](https://docs.godotengine.org/en/4.4/tutorials/export/exporting_for_web.html) | Open-source engine | Browser rendering from C# | C# projects cannot be exported to the web in Godot 4; a [prototype](https://github.com/raulsntos/godot4-web-dotnet-prototype) and a pull request exist, with no committed date ([forum](https://forum.godotengine.org/t/is-there-an-update-on-exporting-c-projects-to-web/128821)). |
| [Silk.NET.WebGPU](https://www.nuget.org/packages/Silk.NET.WebGPU/) | Native WebGPU bindings (wgpu-native/Dawn) | Future native backend | No browser target found. The browser path goes through `navigator.gpu`. |
| [WgpuSharp](https://www.nuget.org/packages/WgpuSharp), [WebGPUSharp](https://www.nuget.org/packages/WebGPUSharp/0.5.8), [Istok.WebGPU](https://www.nuget.org/packages/Istok.WebGPU), [ProGPU.Browser](https://www.nuget.org/packages/ProGPU.Browser/) | C# bindings to browser WebGPU from Blazor/WASM, all alpha or preview | Our C13 checkpoint | The closest competition for "C# draws directly in the browser". None is stable, so the space is open. WgpuSharp is no longer only a binding: its recent alphas describe a browser game engine with a scene editor, so it is the rival to watch. |
| [BlazorThree](https://www.nuget.org/packages/BlazorThree), [Kebechet.Blazor.ThreeJS](https://www.nuget.org/packages/Kebechet.Blazor.ThreeJS), [Blazor3D](https://github.com/mattj23/Blazor3D), [ApprenticeFoundryBlazorThreeJS](https://www.nuget.org/packages/ApprenticeFoundryBlazorThreeJS/) | Blazor wrappers over three.js | `Sufficit.Graphics.Babylon` | They wrap a JS object model. None keeps a backend-independent scene in C#. No maintained Babylon.js Blazor library was found, which is a niche we fill. |
| [BepuPhysics2](https://github.com/bepu/bepuphysics2) | Pure C# rigid-body physics (SIMD) | `Physics` (future rigid bodies) | Pure managed code, so it runs in WASM. A candidate for collisions and ragdoll bodies. |
| [JoltPhysicsSharp](https://www.nuget.org/packages/JoltPhysicsSharp/2.8.0) / [Jolt](https://github.com/jrouwe/JoltPhysics) | Native physics with ragdolls and animation↔ragdoll skeleton mapping | `Physics` | Desktop only (native). Its ragdoll and skeleton-mapping design is a good reference ([Vulkan glTF physics tutorial](https://docs.vulkan.org/tutorial/latest/Advanced_glTF/Physics_Integration/01_introduction.html)). |
| Active ragdoll projects ([matieme](https://github.com/matieme/Active-Ragdoll-Character), [sergioabreu-g](https://github.com/sergioabreu-g/active-ragdolls), [Dynamo](https://www.academia.edu/17537898/Dynamo_Dynamic_Data_driven_Character_Control_with_Adjustable_Balance)) | Unity ragdolls that follow animation with PD controllers | `BalanceController` + pendulums | Two-body pattern: the animated pose is the target and physics follows. Balance height is a parameter. No open-source capture-point library was found ([80.lv](https://80.lv/articles/make-your-characters-feel-alive-with-this-self-balancing-active-ragdoll-system)). |
| [meshoptimizer / gltfpack](https://raw.githubusercontent.com/zeux/meshoptimizer/master/gltf/README.md), [Openize.Drako](https://www.nuget.org/packages/Openize.Drako/26.2.0) | Compression codecs | glTF reader | `EXT_meshopt_compression` and Draco are common in published assets. Unity ships a managed meshopt decoder ([Unity docs](https://docs.unity3d.com/Packages/com.unity.meshopt.decompress@0.2/manual/index.html)), which proves a pure C# port is practical. |

## Scope (decided 2026-11-29)

Sufficit.Graphics is a Blazor PBR visualisation component, not a general game engine; see
the [market evaluation](activities/202611301442-market-evaluation.md). Against the table above this means:

- JavaScript engines and Unity are not the competition: they win on features, and lose when the requirement is a
  scene that lives in C# inside a Blazor application.
- The direct rivals are the Blazor WebGPU bindings and the three.js wrappers. None of them offers a GPU-independent
  scene model, glTF read and write, measured render fidelity, picking and live scene updates together.
- Opportunities that only a game needs left this repository's queue; they are marked below.

Not settled: whether multithreaded WebAssembly is a supported feature of .NET 10. Sources conflict (a planned cut in
early 2025, a `Microsoft.NET.WebAssembly.Threading` 10.0.x package, no official statement found). The renderer does
not depend on it.

## Where Sufficit.Graphics stands out

1. **C# owns the scene. The renderer is a mirror.** The Blazor three.js wrappers expose JS objects;
   we keep one .NET model that tests, servers and desktops can use without a GPU.
2. **Character physics comes with the renderer.** Segment masses, pendulum limbs and event-driven
   balance profiles are not offered by any of the .NET graphics libraries we looked at.
3. **One model, several backends.** Babylon.js today; WebGPU or native later without changing
   game code.

## Opportunities, by priority

### P1. Next releases

1. *(dropped: the Babylon.js backend is frozen and will be retired)* **Morph targets in the Babylon backend.** They are already parsed and animated in C#; send
   the targets and weights through `MorphTargetManager`.
2. **`EXT_meshopt_compression` decoder in pure C#.** It is a small, well-specified codec (see
   the Unity port). Draco can come later through a WASM decoder or Openize.Drako. Update 2026-11-29: Draco is
   decoded by a C# port of the reference decoder (`Sufficit.Graphics.Formats.Gltf.Draco`, C17).
3. *(out of the queue: game-only)* **Animation retargeting** in C# (bone-name maps plus rest-pose correction), as in Babylon 9.
   This lets Ultima reuse Quaternius UAL clips on its own rigs.
4. *(done in the WebGPU renderer: delta packets, synchronous zero-copy frames)* **Delta sync.** Send only the nodes that changed and keep a pinned `Float32Array` (or the
   .NET 10 `JSImport` span marshalling) to avoid one allocation per frame.
5. *(done: status line and `tools/bench/gpu-bench.mjs`)* **Diagnostics hook** to read draw calls, frame time and C# update time, like Inspector v2.
6. **Second influence set** (`JOINTS_1`/`WEIGHTS_1`), required by some Mixamo/VRM exports.
7. **More KHR material extensions**: `KHR_materials_transmission`, `clearcoat`, `sheen`,
   `specular` and `ior`. SharpGLTF already covers them, and Babylon `PBRMaterial` can draw them.

### P2. Physics

Out of the queue since the scope decision: these serve a game, not a visualiser. They belong in Ultima or in a
separate package. Kept here as research.

8. **Ragdoll handoff.** When `BalanceController` reports `Fallen`, switch the skeleton to
   physical bodies (BepuPhysics2 is pure C# and works in WASM) with joint limits derived from
   `PendulumSegment`, then blend back on stand-up. Jolt's animation↔ragdoll mapping is the
   reference.
9. **Active-ragdoll PD tracking** (the two-body pattern): drive pendulum targets from the
   animation pose instead of zero, so walking clips keep secondary motion.
10. **Wind and drag** on pendulums (∝ v²·area), for scarves and the accessories Ultima already
    has.
11. **Stepping strategy.** Use the capture point to place the next foot; today the controller
    only budgets for a recovery step.

### P3. Platform

12. **Native WebGPU backend** (C13) over `navigator.gpu`. Started on 2026-11-28 as
    `Sufficit.Graphics.WebGpu`: C# owns WGSL and the frame packet, and JavaScript only executes them.
    Next: shadows, image-based lighting, morph targets, clustered punctual lights.
13. *(done: C14, Blender in background mode, `Sufficit.Graphics.Formats.Blender` and CLI `convert`)* **USD / FBX
    ingestion** (C14): offline conversion with Blender or the upstream Babylon FBX loader once it lands, emitting GLB
    through `GltfWriter`.
14. **KTX2 transcoding** through Babylon's KTX2 decoder: pass `forcedExtension` and register
    the decoder URL in `BabylonViewOptions`.
15. **Clustered lighting and floating origin** through Babylon options, for large worlds.
16. **glTF validation report** in the CLI (`inspect --validate`), modelled on the Khronos
    validator rules.

## Validation references

- Khronos sample assets used in tests: `glTF-Sample-Assets` (24 models; see
  [foundations and formats](activities/202611301355-foundations-and-formats.md#evidence)).
- Visual parity was checked against Babylon.js's own glTF loader with the same camera and lights.
