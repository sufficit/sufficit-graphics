# Sufficit.Graphics

A 3D visualisation component for Blazor, written in C#: product viewers, configurators, digital
twins and 3D dashboards without leaving .NET. You build, load, animate and edit scenes in C#; the
library draws them with physically based rendering on WebGPU. The scene model does not depend on
the GPU, so it also runs in tests and on servers.

It is a component, not a game engine: no editor, no scripting runtime, no asset pipeline of its
own. glTF is the asset format.

- **Scene model in pure C#.** Nodes, meshes, PBR materials (metallic-roughness), textures,
  cameras, punctual lights, skins, morph targets, keyframe animation with cross-fade, and
  procedural meshes. No GPU dependency; trimmable and AOT-compatible.
- **Formats.** glTF 2.0 and GLB, both read and write, including Draco-compressed meshes (pure C# decoder, also in
  WebAssembly). OBJ and MTL, read only. FBX and USD (`usd`, `usda`, `usdc`, `usdz`) through offline conversion with a
  local Blender.
- **Character physics.** de Leva segment masses, centre of mass, damped pendulums for limbs,
  and an inverted-pendulum balance controller. Balance profiles (`normal`, `drunk`,
  `focused`, `fatigued`, or blends) can be switched by game events.
- **Native WebGPU renderer for Blazor.** C# owns the WGSL shaders (metallic-roughness PBR),
  the camera, skinning matrices, transparency sorting and the per-frame draw list. A thin
  JavaScript layer only forwards resources and one binary packet per frame to `navigator.gpu`.
  On WebAssembly the packet is read in place, with no copy and no asynchronous round trip.
- **Live scenes.** Add, remove or replace nodes, meshes, materials and lights after loading, or
  edit a material in place: the next frame shows it, only what is new is uploaded, and what nothing references any
  more is released from the GPU.
- **Picking.** `Scene.Raycast` in the core, and an `OnPick` event on `<WebGpuView>` with the
  node, the primitive and the point under the pointer.
- **Compressed assets.** Meshopt-compressed geometry and animation are decoded in C#. KTX2 /
  Basis Universal textures are transcoded to BC7, ASTC or ETC2 (whichever the GPU has) and stay
  compressed in video memory, a quarter of RGBA8; the transcoder is downloaded only when a
  KTX2 texture appears.
- **No fallback renderer.** When the browser has no WebGPU, `<WebGpuView>` shows why and what the
  user can do (HTTPS, a newer browser, a flag or driver), or your own content through the
  `Unavailable` template. The Babylon.js backend was removed on 2026-11-29; its package
  (`Sufficit.Graphics.Babylon`, up to 1.0.x) is no longer published.

[Live viewer](https://sufficit.github.io/sufficit-graphics/) ·
[Plan](docs/PLAN-GRAPHICS.md) ·
[Documentation index](docs/README.md) ·
[Market evaluation and scope](docs/activities/202611301442-market-evaluation.md) ·
[Similar projects and opportunities](docs/RESEARCH-SIMILAR-PROJECTS.md) ·
[Renderer comparison](docs/RESEARCH-RENDERER-COMPARISON.md)

## Packages

| Package | Contents |
|---|---|
| `Sufficit.Graphics` | Scene graph, assets, animation, `MeshBuilder` |
| `Sufficit.Graphics.Formats.Gltf` | `GltfReader` (glTF and GLB) and `GltfWriter` (GLB) |
| `Sufficit.Graphics.Formats.Gltf.Draco` | `DracoDecoder` for `KHR_draco_mesh_compression` (pure C# port of the Draco decoder, Apache-2.0) |
| `Sufficit.Graphics.Formats.Blender` | `BlenderConverter`: FBX and USD to GLB through Blender in background mode (desktop and server) |
| `Sufficit.Graphics.Formats.Obj` | `ObjReader` (OBJ and MTL) |
| `Sufficit.Graphics.Physics` | `BalanceController`, `DampedPendulum`, `SegmentMassTable`, `SupportPolygon` |
| `Sufficit.Graphics.WebGpu` | `<WebGpuView>` component and `WebGpuRenderer` (own renderer, WebGPU) |
| `Sufficit.Graphics.WebGpu.Native` | `NativeRenderer`: the same renderer on the desktop (Dawn over Vulkan, Metal or Direct3D 12), offscreen to an image or into a window |
| `Sufficit.Graphics.Cli` | `sufficit-graphics inspect`, `convert` and `render` (.NET tool; glTF with Draco or meshopt, OBJ, FBX, USD) |

## glTF coverage

The reader supports:

- Embedded, external and GLB buffers.
- Sparse accessors and normalised or quantised attributes (`KHR_mesh_quantization`).
- All primitive modes.
- Skins, morph targets, and animations with `LINEAR`, `STEP` and `CUBICSPLINE`
  interpolation, including weights.
- Cameras.
- Extensions: `KHR_lights_punctual`, `KHR_texture_transform`, `KHR_materials_unlit`,
  `KHR_materials_emissive_strength`, `EXT_texture_webp`, and `KHR_texture_basisu` (KTX2: the
  WebGPU renderer transcodes it to a compressed format the GPU supports).
- `EXT_meshopt_compression`, decoded in C#: attribute, triangle and index streams with the
  octahedral, quaternion and exponential filters (the output of `gltfpack -c` and `-cc`).
- `KHR_draco_mesh_compression` with the `Sufficit.Graphics.Formats.Gltf.Draco` package (`options.UseDraco()`).
- `KHR_materials_variants`, read and written: `scene.MaterialVariants` lists the variants and
  `scene.SelectVariant("beach")` (or an index; `ResetVariant()` for the defaults) switches the materials.
- `KHR_materials_diffuse_transmission` (thin translucent leaves, paper, porcelain), read and written.
- `EXT_mesh_gpu_instancing`, read and written: `node.Instances` (`NodeInstances`) holds per-instance translation,
  rotation and scale; the renderer batches them into instanced draws without a node per instance, and picking,
  annotations and occlusion report and follow the instance (`RayHit.Instance`, `Annotation.Instance`).

Draco files read without that package fail with a message that names it. Other unsupported required extensions fail
with a clear message.

Validated against 24 Khronos glTF sample assets and 150 production assets. The production
assets are Quaternius characters with 65 joints and 43 clips, Stylized Nature MegaKit
glTF and OBJ files, and Ultima's GLBs. Every asset also passes a GLB round trip.

## Other formats

| Format | How | Where it runs | Notes |
|---|---|---|---|
| glTF / GLB | `GltfReader`, `GltfWriter` | Everywhere, including WebAssembly | Reference format of the scene model |
| glTF with meshopt | `GltfReader` (built in) | Everywhere, including WebAssembly | `EXT_meshopt_compression` |
| glTF with Draco | `new GltfReadOptions().UseDraco()` | Everywhere, including WebAssembly | Bitstream 2.2 meshes (edgebreaker and sequential); bit-identical to google/draco on the 253 Khronos sample primitives |
| OBJ / MTL | `ObjReader` | Everywhere | Read only |
| FBX | `BlenderConverter` or `sufficit-graphics convert` | Desktop and server with Blender 4.2+ | Meshes, materials, textures, skins, animations |
| USD, USDA, USDC, USDZ | `BlenderConverter` or `sufficit-graphics convert` | Desktop and server with Blender 4.2+ | Skeletal animation; transform time samples are baked |

```csharp
using Sufficit.Graphics.Formats.Blender;
using Sufficit.Graphics.Formats.Gltf.Draco;

var draco = GltfReader.Load("compressed.gltf", new GltfReadOptions().UseDraco());
var fbx = BlenderConverter.Create().Load("character.fbx");      // Blender from PATH or SUFFICIT_BLENDER
```

## Usage

```csharp
using Sufficit.Graphics;
using Sufficit.Graphics.Animation;
using Sufficit.Graphics.Formats.Gltf;

var scene = GltfReader.Load("character.glb");
var player = new AnimationPlayer();
player.Play(scene.FindAnimation("Walk_Loop")!);
player.Update(1 / 60f);          // writes the pose into the nodes
GltfWriter.Save(scene, "copy.glb");
```

Blazor with the native WebGPU renderer (no third-party engine):

```razor
<WebGpuView Scene="scene" OnFrame="dt => { player.Update((float)dt); return ValueTask.CompletedTask; }" />
```

Click to pick, and change the scene while it is displayed:

```razor
<WebGpuView Scene="scene" OnPick="Picked" />

@code {
    void Picked(PointerPick pick)
    {
        if (pick.Hit is not { } hit) return;                       // the click missed every mesh
        hit.Primitive.Material!.EmissiveFactor = new(1, .6f, .1f); // edited in place, uploaded on the next frame
        scene.Add(new Node("marker") { Translation = hit.Point, Mesh = markerMesh });
    }
}
```

When WebGPU is missing, replace the default panel with your own content:

```razor
<WebGpuView Scene="scene">
    <Unavailable Context="gpu">
        <p>@gpu.Message @gpu.Hint</p>   @* gpu.Reason: InsecureContext, NotSupported, NoAdapter or Failed *@
    </Unavailable>
</WebGpuView>
```

Desktop, offscreen, with the same frame packet and WGSL replayed through native WebGPU (Dawn). On Linux, Dawn needs
libc++ (`apt install libc++1`):

```csharp
using Sufficit.Graphics.WebGpu.Native;

using var renderer = NativeRenderer.Create();
renderer.Load(GltfReader.Load("DamagedHelmet.glb"));
renderer.Render(1280, 720).SavePng("helmet.png");
```

In a window, pass the platform handles from your windowing library (Win32, X11, Wayland or a Metal layer) and call
`Present` once per frame with the drawable size in pixels. `samples/Sufficit.Graphics.Desktop` does it with SDL3:
mouse orbit, wheel zoom, animation playback and resizing.

```csharp
using var renderer = NativeRenderer.CreateForWindow(NativeWindowHandle.FromXlib(display, window));
renderer.Load(scene);
while (running) renderer.Present(width, height, deltaSeconds);
```

Shapes and textures made in code, and pixels read back from a frame (C34; notes for games in
[docs/examples/GAME-INTEGRATION.md](docs/examples/GAME-INTEGRATION.md)):

```csharp
using Sufficit.Graphics.Geometry;

var post = MeshBuilder.Cylinder(.08f, 1.6f, pivot: MeshPivot.Base, material: wood);   // also Cone, TaperedCylinder,
var ball = MeshBuilder.Icosphere(.5f, subdivisions: 3, material: stone);              // Torus, Capsule(r, h, MeshPivot.Center)
var ground = Image.FromPixels(512, 512, rgba);       // raw texels: no PNG encode, mips built on the GPU
ground.SetPixels(repainted);                         // written into the same texture on the next frame
var normals = NormalMaps.FromHeights(256, 256, heights, strength: 2);

var frame = await renderer.ReadPixelsAsync();        // the next frame as on screen (RGBA8); PixelRegion, PixelSource.LinearScene
var brightness = frame.Average();                    // NativeRenderer.ReadPixels() natively; PostPixelsAsync from a worker
```

Balance with event-driven profiles:

```csharp
using Sufficit.Graphics.Physics;

var balance = new BalanceController(gravity: Gravity.Default) { Profile = BalanceProfile.Normal };
balance.Profile = BalanceProfile.Lerp(BalanceProfile.Normal, BalanceProfile.Drunk, intoxication);
balance.Impulse(new(110, 0), bodyMass: 75, centerHeight: .98);   // N·s
var state = balance.Advance(new BalanceInput(com, leftFoot, rightFoot, soleHalfExtents, speed, dt));
```

Command line:

```bash
dotnet run --project tools/Sufficit.Graphics.Cli -- inspect path/to/assets
dotnet run --project tools/Sufficit.Graphics.Cli -- convert model.obj model.glb
dotnet run --project tools/Sufficit.Graphics.Cli -- render model.glb out.png --preset fidelity --radius 3 --fov 45
dotnet run --project tools/Sufficit.Graphics.Cli -- render demo:night out.png --radius 18 --fov 50 --elev 12 --compare golden.png
dotnet run --project tools/Sufficit.Graphics.Cli -- render demo:glass part.png --region 100,50,120,80 --linear linear.png
dotnet run --project tools/Sufficit.Graphics.Cli -- convert character.fbx character.glb   # needs Blender
```

## Renderers

The [viewer](https://sufficit.github.io/sufficit-graphics/) uses the native WebGPU renderer; a
browser without a WebGPU adapter gets an explanation instead of an image.

Telemetry and debugging (diagnostics, per-pass GPU time, GPU memory, debug views, inspector, frame capture,
OpenTelemetry) have runnable examples in [docs/examples/TELEMETRY-AND-DEBUGGING.md](docs/examples/TELEMETRY-AND-DEBUGGING.md).

Fidelity is measured, not claimed. Over the 86 scenarios of the Khronos glTF Render Fidelity suite,
scored against the Blender Cycles path-traced goldens (RMS colour distance in dB, lower is closer),
the renderer averages -18.45, ahead of Filament (-18.22), the glTF Sample Viewer (-17.57), Babylon.js
(-17.47) and model-viewer on three.js (-17.43), each over its own scenario set. The largest remaining
gaps are where the path tracer differs by construction: thin-film colour on the iridescence scenes and
ray-traced occlusion in deep creases (SciFiHelmet). Per-scenario numbers are in
[FIDELITY-RESULTS.md](docs/FIDELITY-RESULTS.md); the method is in the
[renderer comparison](docs/RESEARCH-RENDERER-COMPARISON.md).

Viewer query options: `demo=live` (a scene edited four times a second; click a shape to pick it), `demo=forest&count=N` (instancing and culling stress test), `demo=crowd&count=N` (skinned characters as one `SkinnedCrowd`; `nodes=1` one node hierarchy each, `names=1` a name label each, `shadowlod=0` shadows cast by the full meshes), `demo=meadow&count=N` (grass culled on the GPU; `culling=cpu` for the CPU path, `grassshadow=<m>` the distance within which grass casts shadows), `demo=lake` (water, `calm=1` for
a mirror), `demo=night` (fog, spot and point lights), `demo=terrain` (layered terrain material; `composed=1` bakes it on
the CPU instead, `terrainq=high|medium|low` its quality level), `sky=noon|morning|sunset|dusk|night|<hours>` (procedural sky; `lat=`, `day=`, `haze=`, `moonphase=`,
`daycycle=<seconds per day>`, `skyq=high|medium|low` its quality level, `skyangle=`, `skyinterval=`, `skybudget=` its update policy), `wind=`, `winddir=`, `rain=`, `fog=`, `fogsteps=8|16|32` (volumetric samples per output pixel, default 32), `fogscale=1|2` (fog resolution divisor, default 1), `envint=`, `elev=`, `azim=`, `preset=fidelity`, `env=<url.hdr>` or `env=none`,
`skybox=1`, `tonemap=none|agx|aces`, `exposure=`, `envrot=` (degrees), `bg=r,g,b` (background, 0..1),
`embed=1` (canvas only), `still=1` (rest pose), `debug=<DebugView>` (for example `basecolor`, `roughness`,
`shadingnormal`, `uv0`, `shadowcascades`, `lightclusters`), `stats=1` or `stats=open` (the diagnostics overlay), `variant=<name or index>`
(material variant; a selector appears when the model has variants), `annotations=1` (demo hotspots anchored on the
model; click one to open its label), `readback=1` (the pixel readback probe of `tests/visual/readback.mjs`),
`radius=` with `fov=` for a fixed (0, 0, radius) camera, and `worker=1` (the same scene, options and status line rendered
in a dedicated worker; see below).

### Rendering in a worker

A renderer can run in a dedicated worker on an `OffscreenCanvas`, so the page's UI thread does no frame work. The worker
runs a plain .NET WebAssembly runtime (no Blazor) and creates the renderer with
`WebGpuRenderer.CreateAsync(JSObject canvas, hostModuleUrl, options, onFrame)`; the page forwards the canvas's CSS size
(`ResizeAsync`) and input (`PointerAsync`, `WheelAsync`), receives annotation placements (`SendAnnotations`, page side
`receiveAnnotations` in `sufficit-graphics-webgpu-annotations.js`) and pixels (`PostPixelsAsync`).

The viewer's `worker=1` is the reference ([worker hosting](docs/activities/202612021321-worker-hosting.md)): the Blazor
page keeps the bar, the status line and the labels; `wwwroot/viewer-worker.js` boots the viewer's own published `_framework/dotnet.js` in
a module worker (the files the page already downloaded, so no second download and one AOT compile) and calls
`ViewerWorker`'s `[JSExport]` entry points, which build the same `ViewerSession` the page builds from the same address.
Every visual regression scenario renders identically on both paths (`tests/visual/run.mjs --worker`), and
`tests/visual/readback.mjs` reads pixels from a real worker. The page path's scene inspector (`inspector=1`) is the one
viewer feature the worker path lacks: it reads the scene graph, which stays in the worker. At the same frame rate, the page's main thread went
from 3 to 13% busy to 0.1% on the desktop (60 fps) and from 36 to 81% to at most 3% on a Galaxy A51 (DamagedHelmet, a
2,000-tree forest, 200 animated characters; `tools/bench/gpu-bench.mjs --worker` reports it as "page busy").

Telemetry and debugging, in the browser and natively:

```razor
<div style="position:relative;height:480px">
    <WebGpuView Scene="_scene" OnReady="r => _renderer = r" OnDiagnostic="d => _log.Add(d)" />
    <WebGpuDiagnostics Renderer="_renderer" />  @* fps, C#/JS/GPU ms per pass, draws, packet KiB, GPU memory, diagnostics, debug view, cost toggles *@
</div>
```

- `WebGpuDiagnostic` (code, severity, source, message, detail, resource id) reports WGSL compiler messages, validation
  and out-of-memory errors, device loss, texture, frame and environment failures, with the same stable
  `WebGpuDiagnosticCode` values from `WebGpuRenderer.Diagnostic` and `NativeRenderer.Diagnostic`.
- `SceneLighting.DebugView` shows a material, geometry or lighting channel (names follow the glTF Sample Renderer), the
  wireframe or the overdraw count.
- `WebGpuStats.Memory` and `NativeRenderer.Memory` estimate GPU bytes per category, computed in C#.
- .NET `Meter` and `ActivitySource` named `Sufficit.Graphics`: frame build and GPU time, packet and upload bytes,
  diagnostics by code, gauges of resident GPU memory, draws and instances per live renderer, and traces of loads,
  uploads, glTF reads and decoders (OpenTelemetry or `dotnet-counters`).
- `Labels = true` names GPU objects and groups passes by kind for validation messages and captures;
  `NativeRenderer.CaptureNextFrame` writes a RenderDoc capture when RenderDoc is loaded.
- `ReloadShadersAsync` / `NativeRenderer.ReloadShaders` replace the WGSL modules at runtime (`WgslSources` exports and reads
  them); the desktop sample reloads on save with `--shaders <dir>` and the viewer polls `shaders=<url>`.
- `<SceneInspector Renderer="r" />` shows the node tree (visibility, transforms), materials, lights, variants and
  annotations, and a click on the canvas selects and highlights a node.
- `CaptureAsync` records frames into a `.sgcap` file (resources, environment and packets; the overlay has a download
  button), and `NativeRenderer.Replay` or `sufficit-graphics replay file.sgcap out.png` replays it headless, without the
  application that drew it.
- `ReadPixelsAsync` (browser, main thread or worker) and `NativeRenderer.ReadPixels` read the frame back: the output as
  on screen or the linear HDR scene, whole or a region; the overlay's "Frame PNG" button downloads it. This is how to
  check images where page screenshots of software WebGPU or an `OffscreenCanvas` are empty.
- `Scene.LoadNotes` lists what the glTF reader ignored, required or derived (extensions, normals, tangents, KTX2,
  Draco); renderers report them as `UnsupportedExtension` and `AssetInfo` diagnostics, and `inspect` prints them.
- A lost device (driver reset, GPU process crash) is recreated and every resource uploaded again, with a diagnostic per
  step (`DeviceRecoveryAttempts`, 3 by default).
- `MemoryBudget` in the options raises `MemoryBudgetExceeded` when the estimate goes above it.
- A texture larger than the device's `maxTextureDimension2D` is halved until it fits (a KTX2 file is drawn white), with a
  `TextureTooLarge` diagnostic, instead of failing validation.
- With `GpuTiming = true` in the options, `WebGpuStats.GpuMs` and `Passes` (and `NativeRenderer.GpuMs` and `Passes`) give
  the GPU time per pass kind from timestamp queries, when the adapter has `timestamp-query`.

| | WebGPU renderer |
|---|---|
| Shaders and lighting | WGSL in C#, glTF reference BRDF |
| Skinning | Joint matrices computed in C#, applied on the GPU; crowds (`SkinnedCrowd`): one instanced draw per mesh and material for many characters, a joint palette per instance (`NodeInstances.Poses`), poses evaluated in C# less often far away and outside the view, simpler meshes by distance |
| Browsers | WebGPU (Chrome, Edge, Safari 26, Firefox 141+) |
| Image-based lighting | Split-sum IBL with GGX prefilter on the GPU, diffuse from the roughness-1 prefiltered mip, multiple-scattering compensation; `.hdr` environments or the built-in neutral studio; optional skybox |
| Sky | Physically based procedural sky (`SceneLighting.Sky`: Rayleigh, Mie and ozone with multiple scattering, after Hillaire 2020) from time of day, latitude and date: background, sun and moon discs with lunar phase, stars, sun or moon as the directional light, exposure adaptation, and image-based lighting regenerated from it as the sun moves (evaluated in C#, throttled and spread over frames, pooled maps); `SkyQuality` (`High`, `Medium` the mobile default with a smaller table, cube and prefilter, `Low`) decided per device class |
| Output | Linear HDR target (MSAA), specular anti-aliasing, alpha-to-coverage, SSAO (its own pass, at half resolution on mobile GPUs), bloom, output pass with PBR Neutral, AgX or ACES and the exact sRGB curve |
| Lights | glTF punctual lights (candela/lux per spec): up to 8 directional lights, and up to 4,096 point and spot lights with clustered forward shading (16x9x24 clusters built in C#) |
| Morph targets | Yes (GPU, weights per frame from C#) |
| Nature | Wind (GPU vegetation sway shared with physics drag), rain streaks, wet surfaces, water with Gerstner waves, planar mirror, refraction and foam |
| Light effects | Cascaded sun shadows (up to 4, texel-snapped), shadows for the strongest spot (up to 8) and point lights (up to 4, cube maps) with Poisson filtering, alpha-tested shadow casters, shadow maps cached while nothing they show changes, far cascades redrawn every few frames and a stepped sun where the device class asks for it, shadow proxy meshes (`Node.ShadowMesh`), volumetric fog with light cones and point-light halos |
| Throughput | Frustum culling in C# (camera, light and mirror), automatic instancing and `EXT_mesh_gpu_instancing`, GPU culling of large instance sets (a compute pass writing `drawIndexedIndirect` arguments, with draw distance and fade), delta packets (only changed objects are sent), synchronous zero-copy frames on WebAssembly, a frame builder that allocates nothing on steady frames, live scene updates, WASM AOT viewer, per-frame C#/JS timings |
| Terrain | Layered terrain material (`Material.Terrain`): up to four tiling layers (base colour with height, normal, roughness, metallic, repeats) blended per pixel by a small splat map, with optional height blending; layers shared by every chunk, no extra texture samples, behind its own shader feature bits (scene-model extension, not glTF); `TerrainQuality` (`High`, `Medium` without normal maps, the mobile default, `Low` without height blending) decided per device class |
| Materials | Metallic-roughness plus `KHR_materials_ior`, `specular`, `clearcoat`, `sheen`, `transmission`, `volume`, `iridescence`, `anisotropy`, `dispersion`, `diffuse_transmission`, `unlit`, `emissive_strength`, with their textures; `pbrSpecularGlossiness` converted on load; `texCoord` and `KHR_texture_transform` on every slot, two UV sets |
| Configurators | `KHR_materials_variants`: every variant's materials stay resident and switching only changes material ids (no geometry upload, no object resent, nothing allocated on later frames). Annotations (hotspots): `scene.Annotations` anchored to nodes, projected in C# each frame, hidden by a facing test and an occlusion test against the C# scene spread over frames, rendered as HTML over the canvas through `<WebGpuView AnnotationTemplate>` with click events; a renderer in a worker posts the placements to its page (`SendAnnotations`, page side `receiveAnnotations`) |
| Missing | cube and array KTX2, render bundles |

Third-party code: the WebGPU package ships the Basis Universal transcoder (Apache-2.0), unmodified;
see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## Conventions

- Right-handed, +Y up, metres, glTF units (lux and candela for lights).
- `System.Numerics` row-vector matrices. glTF column-major arrays map element by element.
- Default gravity is 9.8 m/s².
- Each class or record lives in its own file, and no file exceeds 400 lines. The test suite
  enforces both rules.

## Development

```bash
dotnet test Sufficit.Graphics.slnx
dotnet run --project samples/Sufficit.Graphics.Viewer
```

FBX and USD are converted to glTF offline through Blender (C14), and Draco decoding is pure C# (C17). See the
[documentation index](docs/README.md). Tests that need third-party samples or Blender skip without them:

```bash
tests/samples/fetch-samples.sh            # Khronos Draco samples, assimp FBX and usd-wg USD files (not committed)
SUFFICIT_BLENDER=/path/to/blender dotnet test Sufficit.Graphics.slnx
```

Test tiers (unit, GPU, samples, Blender), coverage and how to add a test: [tests/README.md](tests/README.md).

## License

[MIT](LICENSE). `Sufficit.Graphics.Formats.Gltf.Draco` is a port of the Apache-2.0 Draco decoder and is distributed under
the Apache License 2.0 (see its `NOTICE`).
