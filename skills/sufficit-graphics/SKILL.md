---
name: sufficit-graphics
description: "Use, measure and debug the Sufficit.Graphics library from inside its repository: show a scene with WebGpuView, read renderer telemetry (WebGpuStats, GPU memory estimates, the WebGpuDiagnostics overlay, the viewer status line, GPU benchmarks, packet sizes), and diagnose blank or wrong frames (WebGPU availability, structured diagnostics for WGSL and validation errors, debug views, packet layout, environment loading, visual and fidelity regressions, the native executor). Use when working on code in sufficit-graphics or an app that references Sufficit.Graphics and something renders wrong, slow or not at all."
metadata:
  author: "Sufficit"
  version: "1.12.0"
---

# Sufficit.Graphics: usage, telemetry and debugging

Repository-local skill. For the full consumer API (animation, picking, live scene edits, asset preparation) read the
shared skill `sufficit-ai-skills/skills/sufficit/sufficit-graphics`. For the rules of this repository read
[AGENTS.md](../../AGENTS.md) first; it wins over this text. The active plan (scope, decisions, pending work) is
[docs/PLAN-GRAPHICS.md](../../docs/PLAN-GRAPHICS.md); [docs/README.md](../../docs/README.md) indexes the completed
activities, research and examples.

The public API changes between builds. Check the members in `src/` before relying on a name below.

## 1. Use

Product scope (owner's decision, 2026-11-29): a Blazor PBR visualisation component. It is not a game engine. Rain,
water, wind and volumetric fog are frozen. There is a single WebGPU renderer, with no Babylon.js fallback.

```razor
<div style="height:480px">
    <WebGpuView Scene="_scene" Options="_options" OnReady="r => _renderer = r"
                OnUnavailable="a => _why = a" OnError="m => _error = m" />
</div>
@code {
    private readonly WebGpuViewOptions _options = new() { SampleCount = 4, Ground = false };
    private Scene? _scene; private WebGpuRenderer? _renderer; private WebGpuAvailability? _why; private string? _error;
    protected override async Task OnInitializedAsync() =>
        _scene = GltfReader.Read(await Http.GetByteArrayAsync("models/chair.glb"), new GltfReadOptions().UseDraco());
}
```

- **Draco.** `UseDraco()` comes from the `Sufficit.Graphics.Formats.Gltf.Draco` package (Apache-2.0). Without it,
  Draco files fail with a message naming the package.
- **Lighting.** Set it on `renderer.Lighting` (`SceneLighting`): `Environment` (an `EnvironmentMap`, e.g.
  `EnvironmentMap.FromRadianceHdr(bytes)`), `ToneMapping`, `Exposure`, `Shadows`, `SpotShadows`, `PointShadows`,
  `Bloom`, `AmbientOcclusion` (and `AmbientOcclusionQuality`: `Automatic` is half resolution on mobile GPUs, full
  elsewhere), `Sharpness` and `DepthOfField` (0, the default, costs nothing; `FocusDistance` 0 follows the camera target), `Background`. Transmissive materials cast coloured shadows
  (`TransmissiveShadows`, `TransmissiveShadowMapSize`). `MaxLightsPerPixel` caps the point and spot lights shaded per pixel
  (each light cluster keeps the most significant, ranked in C# by `LightClusters.Significance`; 0, the default, is no limit).
- **Fog sampling.** At renderer creation, set `WebGpuViewOptions.FogSteps` or `NativeRendererOptions.FogSteps`
  to 32 (default), 16 or 8. To opt in only on mobile, set `options.Mobile!.FogSteps = 16`. The viewer accepts
  `fogsteps=16` on both hosts. Fewer samples preserve the output resolution but can miss thin light shafts and
  shadow detail. Compare against 32 steps in the target scene and check the effective `RenderQuality.FogSteps`.
- **Shadow map caching (C25).** A shadow layer (cascade, spot slot, point face) is drawn again only when its light projection
  or one of its casters changed (object entry, visibility, mesh or material, skinned or morphed pose, wind); a structure or
  material change, a full packet and a reallocated array redraw everything. A still scene draws its maps once. Read
  `WebGpuStats.ShadowPasses` / `NativeRenderer.ShadowPasses` (`ShadowPassCounts`: drawn, cached), the `graphics.shadow.passes`
  counter, the overlay's "Shadow maps" row or the status line (`shadow maps n drawn, m cached`). A map that never stops being
  drawn means a caster in it changes every frame (wind, an animated character, an orbiting camera for the cascades).
  `SceneLighting.ShadowMapCaching = false` (viewer `shadowcache=0`) draws every map every frame, to measure their cost.
- **Shadows while things animate (C32).** Caching stops helping when a caster, the camera or the sun moves every frame.
  Five knobs, the first three decided per device class with the rest of `RenderQuality` (`WebGpuViewOptions`, `MobileQuality`,
  `NativeRendererOptions`): `ShadowCascadeInterval` (desktop 1, mobile 2: cascade 1 is redrawn every n frames, cascade 2
  every 2n, cascade 3 every 4n, at most every 8, on different frames; the first cascade is always current; a waiting
  cascade keeps the projection it was drawn with, is fitted 12.5% larger and is redrawn at once when it no longer covers
  its slice of the view), `ShadowLightStep` (browser 0.05 degrees, mobile 0.1, native 0: the cascades are fitted to the
  light again only after it turned that far, while shading follows it every frame) and `DynamicShadowDistance` (desktop 0,
  mobile 30 m: skinned, morphed or wind-swayed casters farther than that cast no shadow; static ones still do, their maps
  are cached). Scene content: `NodeInstances.ShadowDistance` (instances farther than that from the camera cast no shadow,
  CPU and GPU paths) and `Node.ShadowMesh` / `SkinnedCrowd.ShadowMesh` (a simpler mesh casts the node's shadows, primitive
  by primitive; a proxy primitive that is missing casts nothing; morphed and alpha-masked primitives keep their own
  geometry; not used by GPU-culled sets). The status line's `shadow maps n drawn, m cached` counts a waiting cascade as
  cached. Viewer: `cascadeinterval=`, `lightstep=`, `dynshadow=`, `demo=meadow&grassshadow=<m>`, `demo=crowd&shadowlod=0`.
  On a tile-based GPU the first pass of a frame absorbs the frame's vertex and binning work in its timestamp: `cascade
  shadow n ms` there is not the cost of the cascades. Measure a shadow change by the GPU frame and by `shadows=0`.
- **Procedural sky (C27).** `renderer.Lighting.Sky = Sky.Sunset()` (or `Noon`, `Morning`, `Dusk`, `Night`,
  `Sky.Preset(name)`, or `new Sky { TimeOfDay = 17.5f, Latitude = -23, DayOfYear = 355 }`; `SunDirection`/`MoonDirection`
  override the positions) replaces the environment map: the atmosphere (Hillaire 2020: Rayleigh, Mie with `Haze`, ozone,
  multiple-scattering table, `GroundAlbedo`) is evaluated in C# into a sky-view table and a 256x128 map that goes through the
  ordinary environment upload as a 128-texel cube (`EnvironmentMap.CubeSize`), so the background is one cube sample per
  pixel and the image-based lighting follows the sky. The output pass adds sharp sun and moon discs (the moon's phase comes
  from the sun's direction) and stars that turn about the pole (`sky` globals, `SkyState.Write`). The default sun becomes
  the sun through the atmosphere, the moon below -3° of sun elevation; it stays lit with only point and spot lights (a scene
  directional light still replaces it). `AdaptExposure` multiplies `Exposure` by (noon / ground illuminance)^0.6 up to
  `MaxExposureBoost` (16). The map is regenerated when the sun or moon moved `EnvironmentUpdateAngle` (1°), at most every
  `EnvironmentUpdateInterval` (0.5 s), spread over frames within `GenerationBudget` ms (2; the first map and offscreen
  native renders are made at once). Telemetry: `WebGpuStats.SkyEnvironments`, `SkyGenerationMs` (C# time of the last map),
  `SkyFrameMs` (the sky's C# per frame, generation steps included; C33), `Build` (the packet build's C# time by stage, `FrameBuildTimings`), the activity `graphics.sky.generate`, viewer status
  `sky h, n env, x ms, y ms/frame`. Setting `Sky = null` restores the previous lighting exactly. Viewer/CLI:
  `sky=noon|morning|sunset|dusk|night|<hours>`, `lat=`, `day=`, `haze=`, `moonphase=`, `stars=`, `adapt=0`, `skybg=0`, and
  in the viewer `daycycle=<seconds per day>`, `skyangle=`, `skyinterval=`, `skybudget=` (the update policy).
- **Sky quality (C33).** `SkyQuality` (`WebGpuViewOptions.SkyQuality`, default `High`: the sizes above; `MobileQuality.SkyQuality`,
  default `Medium`; `NativeRendererOptions.SkyQuality`; reported by `RenderQuality.SkyQuality` and `Summary`, "sky medium")
  sizes each generation (`SkyDetail`): `Medium` is a 40x16 table of 8-step marches, the same 256x128 map and a 64-texel cube
  with four specular mips prefiltered with 16 base samples; `Low` a 40x12 table of 6 steps, a 128x64 map and a 32 cube with
  three mips and 12 samples. On a Mali-G72 every new map at `High` cost 130 to 140 ms of GPU prefilter in one frame (the
  rough mips: their sample count grows with roughness^4); `Medium` takes 30. Maps come from a pool of three
  (`SkyEnvironment.PoolSize`), so a moving sun allocates nothing; map rows are written in runs of 32 texels, so the
  `GenerationBudget` holds on interpreted WebAssembly. Viewer `skyq=`, CLI `--skyq`.
- **Layered terrain (C30).** `material.Terrain = new TerrainLayers { Splat = splatRef, HeightBlend = .25f }` with up to four
  `TerrainLayer` (`BaseColor` RGB + height in alpha, `Normal` RGB + roughness multiplier in alpha, `Color`, `Roughness`,
  `Metallic`, `Scale` repeats across TEXCOORD_0, `HeightScale`, `HeightOffset`,
  `Detail` to multiply the blend below instead of covering it, its splat channel being the strength). Splat RGBA = weights of layers 0-3 (clamp
  its sampler; no splat = layer 0 only). The layers occupy shader slots the fragment already samples (base colours in core
  slots 0-3, sharing the sampler of layer 0's base colour; normals in slots 4, 5, 6 and 9; the splat in 12), so the blend adds
  arithmetic and no sample; the terrain words follow the slot table (`MaterialBlock.TerrainTable`) and the code sits behind
  `ShaderFeatures.Terrain`. Not glTF: the writer ignores it. `Image.FromPixels(w, h, rgba)` uploads procedural textures without a PNG (C34; `Image.FromRgba` still encodes one).
  Viewer `demo=terrain` (`composed=1`: the same ground baked per chunk on the CPU, for A/B), CLI `demo:terrain`.
  **Terrain quality (C31).** `TerrainQuality` is decided at creation like the rest of `RenderQuality`
  (`WebGpuViewOptions.TerrainQuality`, default `High`; `MobileQuality.TerrainQuality`, default `Medium`;
  `NativeRendererOptions.TerrainQuality`; reported by `renderer.Quality.TerrainQuality` and `, terrain medium` in the
  summary): `High` keeps normal maps and height blending, `Medium` neither uploads nor samples the layers' normal maps
  (geometric normal, plain layer roughness), `Low` also mixes the splat weights linearly. It works through feature bits
  (`ShaderFeatures.TerrainNormals`, `TerrainHeight`) and the material block (normal scales and height depth written as 0),
  so nothing changes for other materials. A terrain pipeline never has `ExtensionTextures`: its splat and normal maps are
  read by `extSampleTerrainSplat`/`extSampleTerrainNormal`, and the eleven extension slots it cannot use compile to
  nothing (they were a quarter of the terrain's frame on a Mali-G72). Viewer `terrainq=high|medium|low`, CLI `--terrain`.
- **Textures and shapes made in code (C34).** `Image.FromPixels(w, h, texels, ImagePixelFormat.Rgba8|Rgba16Float|R8)` is
  uploaded as raw texels: C# names the GPU format in the MIME type of `createTexture` (`RawTexels`, e.g.
  `application/x-sufficit-texels;format=rgba8unorm-srgb;bpt=4`) and the executors `writeTexture` it and build the mips as for
  a decoded image; memory is counted at the texel size, oversized images are halved in C#. `image.SetPixels(span)` (same
  size, no allocation) or editing `image.Pixels` plus `MarkPixelsChanged()` bumps `Image.Version`; `FrameBuilder.Sync`
  compares the versions of raw textures (`GpuResources.RefreshTexels`) and the renderer sends `updateTexture` (in place,
  mips rebuilt, recorded in captures as record 11) instead of a new texture. `Image.EncodePng()` for files (glTF export).
  `NormalMaps.FromHeights`/`FromHeightImage` turn heights into a raw RGBA8 normal map. `MeshBuilder.Cylinder`, `Cone`,
  `TaperedCylinder`, `Icosphere` (recursive, 20·4ⁿ triangles; seam and poles duplicated), `Torus` and
  `Capsule(r, h, MeshPivot.Center)` are closed, outward, with unit normals, tangents and UVs (`MeshPivot.Center` default,
  `Base` stands them on y = 0). Point lights follow glTF (1/d² and a range window), not the linear fade of Babylon.js
  standard materials: [docs/examples/GAME-INTEGRATION.md](../../docs/examples/GAME-INTEGRATION.md) has the conversion.
- **Quality per device class (C23).** `RenderQualityDecision` decides once at creation, from the options and the
  adapter's facts (`adapterFacts()`: description and optional features, before the device exists): `DeviceClass`
  (`Automatic` recognises ARM Mali, Qualcomm Adreno and PowerVR; override with `WebGpuViewOptions.DeviceClass`), then the
  desktop options as they are or `WebGpuViewOptions.Mobile` (`MobileQuality`: MSAA 4, shadow map 1024, at most 2
  cascades, 4 bloom levels, pixel ratio cap 2, automatic AO = `Medium`, f16 off, dynamic resolution at 30 fps from 50%
  to 100%, and since C25 at most 2 spot and 1 point shadows at 512 and 256 texels, a 4-tap local-shadow filter and 8 lights
  per pixel, since C31 terrain quality `Medium`, and since C33 sky quality `Medium`; `LocalShadowBudget` applies the caps, `SceneLighting`'s smaller values still win). Set one property of `Mobile` to override it, or `Mobile = null` for the same options everywhere.
  `renderer.Quality` (`RenderQuality`, `Summary`) reports the choice; `WebGpuStats.Quality`, `RenderScale`, `PixelRatio`
  and `CanvasScale`, the overlay's "Quality" row and the viewer status line (`scale n%`, `canvas ratio r`, `quality ...`)
  show it.
- **Dynamic resolution.** `WebGpuViewOptions.DynamicResolution` / `MobileQuality.DynamicResolution` (`TargetFrameTime`,
  `MinScale`, `MaxScale`, `Step`): `RenderScale` (C#) measures the time between frames and steps the render scale with
  hysteresis (down at 15% over the target, up when the time predicted at the larger size is 15% under it, a step that
  did not make frames 8% faster is undone). Decisions read the mean of the last 20 frame times without the fastest and slowest two (C26: C23's exponential
  average took the first frame after a resize at full weight, so one stall there undid a useful step); an undone step
  holds the scale for a back-off of 4 s of frame time, doubled per further useless try from the same scale up to 32 s,
  lifted early when frames at the kept scale get 15% slower. `RenderScaleConvergenceTests` drive it with a synthetic
  device (`FrameTimeModel`: fixed + pixel cost, noise, stalls, spikes); extend those for controller changes. Header words 43 and 44 carry the render size, the executors size the scene
  targets to it and `fsOutputScaled` scales it up to the canvas. Off on the desktop by default. Canvas (C24): once a scale
  below the canvas has held for 90 frames, C# asks for a smaller canvas backing store (header word 45, thousandths of the
  full pixel ratio; `RenderScale.CanvasRequest`) and the executor's `resize()` applies it, never below
  `DynamicResolution.MinPixelRatio` (default 1, sent as the `minPixelRatio` option), and reports the scale it applied
  with every frame (the last argument of `Frame`/`OnFrame`); the render targets cover the rest, and a step up beyond the
  canvas raises it at once. The compositor scales the canvas up; pointer input, picking and annotations are in CSS pixels
  and the overlay is HTML, so none of them change. On the A51 the output pass went from 8.5 to 2.5 ms (helmet 30 to 39
  fps). The worker host gets it from the same executor code (it owns the `OffscreenCanvas` size; the host only reports CSS
  size and ratio through `ResizeAsync`); the native executor ignores the word (its host sizes the surface). Viewer:
  `minratio=` (a value at or above the canvas's ratio keeps the canvas full, i.e. the C23 behaviour), `minscale=`
  (`MinScale` may go below 0.5: pixel cost follows the square of the scale, but below the canvas floor the output pass
  scales up bilinearly, so the image softens and thin features shimmer; the mobile default stays 0.5).
- **Half precision.** `WebGpuViewOptions.HalfPrecision` (and `MobileQuality.HalfPrecision`, `NativeRendererOptions.HalfPrecision`):
  with `shader-f16` the scene module is `WgslShaders.SceneHalf` (`enable f16`; Fresnel, diffuse and split-sum colour terms
  in f16, GGX D and visibility, positions, shadows and radiance in f32). Off by default: on the Mali-G72 it was 8% slower.
- **Fidelity preset.** `UseFidelityPreset()` reproduces the Khronos Render Fidelity scene: the harness's own encode
  (`ToneMapping.AcesGamma22` at exposure 1/0.6, as `test/renderers/blender-cycles/render.py` applies to the linear
  render), no bloom, no SSAO, environment only.
- **Changing the environment later.** Assigning a new environment after the load is fine; the frame loop uploads it.
  `renderer.EnvironmentReady` turns true once its irradiance and prefiltered cube are in use.
- **Desktop, server and tests.** `Sufficit.Graphics.WebGpu.Native` runs the same frame packet and WGSL on Dawn:
  `NativeRenderer.Create()` (or `TryCreate`), then `Load(scene)`, then `Render(w, h).SavePng(path)`. In a window:
  `NativeRenderer.CreateForWindow(NativeWindowHandle.From...)` and `Present(w, h, dt)` per frame
  (`samples/Sufficit.Graphics.Desktop`). On Linux it needs `libc++1` and LLVM's `libunwind.so.1` (without root,
  link LLVM's `libc++.so.1`, `libc++abi.so.1` and `libunwind.so.1`, which the Android NDK has, into a directory on
  `LD_LIBRARY_PATH`). KTX2 textures need the `Sufficit.Graphics.WebGpu.Native.Ktx2` package and
  `new NativeRendererOptions().UseKtx2()`; WebP works out of the box.
- **Many copies of one mesh.** Set `node.Instances = new NodeInstances(translations, rotations, scales)` (or read
  `EXT_mesh_gpu_instancing`) instead of a node per copy: the parts batch into the same instanced draws, a still set costs
  a depth per instance per frame, `instances.Set(i, ...)` resends only that instance, and `RayHit.Instance` /
  `Annotation.Instance` name the copy. Replacing `Instances` (or changing its count) rebuilds the part table.
- **Crowds of skinned characters (C28).** `new SkinnedCrowd(template, count, clips)` takes a node with a mesh and a
  skin (as read from glTF) and the clips that animate its joint nodes; add `crowd.Root` to the scene, then
  `Place(i, position, rotation)`, `Play(i, clip, time, speed)` and once per frame
  `Update(dt, camera.Position, camera.View * camera.Projection(renderer.Aspect))`. Every character sharing a mesh and
  material is one instanced draw with its own joint palette (`NodeInstances.Poses`, `InstancePoses`: mesh-space joint
  matrices, packed character after character into the frame's joints); poses are evaluated in C# straight into the
  palettes, every frame up close and every 2, 4, 8 frames past `CrowdLod.Distances` (15, 30, 60 m) and every
  `OutOfViewInterval` (8) frames outside the view; `AddLevel(simplerMesh, fromDistance)` swaps meshes by distance
  (`NodeInstances.SetVisible` per instance). `Evaluated` and `InView` report the last update; steady frames allocate
  nothing. Picking tests each character in its own pose. Cost: the palettes of every visible character travel in each
  packet (64 bytes per joint), so 500 twelve-joint characters send about 380 KiB per frame. Viewer: `demo=crowd&count=`
  (`nodes=1` for one node hierarchy per character, `names=1` for labels). `crowd.ShadowMesh = simplerMesh` casts every
  character's shadow with the simpler mesh at any distance (C32; the demo does, `shadowlod=0` turns it off).
- **Vegetation and other large instance sets (C29).** A node whose `Instances` has at least
  `WebGpuViewOptions.GpuCullingThreshold` (4,096) instances, or `Culling = InstanceCulling.Gpu`, is culled on the GPU when
  the adapter has `indirect-first-instance` (`renderer.Quality.GpuCulling`, "GPU culling" in the summary): C# uploads each
  instance's world matrix once (in runs, again when the node or instances move), a compute pass (`cull` WGSL module,
  `RenderPassKind.Culling`) keeps what the camera sees and what lies within the shadow distance and draws each list with
  `drawIndexedIndirect`. `DrawDistance`, `FadeDistance` (shrinking, no discard) and `ShadowDistance` (C32) work on both
  paths, and so does wind.
  Skinned, morphed, blended or transmissive sets stay on the CPU path, as does everything when `GpuCulling = false`.
  `WebGpuStats.GpuCulledInstances` / status `n GPU-culled`; `Instances` counts only what C# culled. 1M clumps cost about
  1 ms of culling on the AMD iGPU; on the A51, 100k cost 2 ms and the grass shading dominates. Viewer `demo=meadow&count=`.
- **Labels in a worker (C28).** A renderer created on an `OffscreenCanvas` (`CreateAsync(JSObject, ...)`) has no DOM, so
  it posts the annotation placements to the page: call `renderer.SendAnnotations()` (or pass a `MessagePort`). The
  executor posts `{ sufficitGraphics: "annotation-names", renderer, version, names }` when the list or a name changes and
  `{ sufficitGraphics: "annotations", renderer, version, data }` when a placement changes (`data`: count, then x, y in
  0..1 of the canvas, depth and `AnnotationVisibility` per annotation, then the version; `AnnotationBuffer`). On the page,
  `import { receiveAnnotations } from "./_content/Sufficit.Graphics.WebGpu/sufficit-graphics-webgpu-annotations.js"` and
  `receiveAnnotations(worker, canvasElement, overlayElement, { create: (name, index) => element })` builds the labels and
  moves them as `WebGpuView` does (the overlay must share the canvas's offset parent; style `.sg-annotation` for the
  default labels). Labels are HTML on purpose: crisp text in any script, CSS, accessibility, clicks, and no font or
  glyph atlas in the GPU path or the native executor.
- **Rendering in a worker (worker hosting, checkpoint 4; `docs/activities/202612021321-worker-hosting.md`).** The
  viewer's `worker=1` is the reference host: the Blazor page transfers its canvas (`transferControlToOffscreen`) to a module worker (`wwwroot/viewer-worker.js`) that
  imports the app's own `_framework/dotnet.js` (boot config inlined since .NET 10, so `dotnet.create()` works in a worker
  without Blazor, on the files the page already cached and the same AOT build), then calls `[JSExport]` entry points
  (`ViewerWorker`): `Start` builds the same `ViewerSession` as the page from the same address and creates the renderer
  with `WebGpuRenderer.CreateAsync(canvas, hostUrl, options, onFrame)`; `Resize`, `Pointer`, `Wheel` (CSS pixels from a
  `ResizeObserver` and the canvas's pointer and wheel listeners on the page), `Command` (the bar's and the overlay's
  controls), `File` (files read by `InputFile` on the page). The worker posts the status line, the bar's controls and,
  with `stats=1`, an overlay snapshot (`WorkerOverlay`) that `WorkerDiagnostics` draws like `<WebGpuDiagnostics>`.
  Everything else of the viewer applies (demos, models, `env=`, sky, terrain, quality, dynamic resolution, debug views,
  labels, pick, `readback=1`, `shaders=`, Frame PNG and `.sgcap`); only `inspector=1` stays on the page path. To debug:
  `tests/visual/run.mjs --worker [--only <name>]` (same goldens), `readback.mjs` (worker pixels against the screenshot
  and the main thread, bytes per steady frame in each runtime), `gpu-bench.mjs --worker` (its "page busy" column is the
  page main thread's task time). A worker failure shows in the status line ("The rendering worker failed: ..."); worker
  console messages appear in the page's DevTools under the worker's context. Per-frame callbacks on Mono WebAssembly
  should complete without an `async` method (a completed `async ValueTask` allocated 80 bytes per frame AOT).
- **FBX and USD.** Use `Sufficit.Graphics.Formats.Blender` or `sufficit-graphics convert`; it needs Blender 4.2 or
  later on the machine.

### Configurators: material variants and annotations

```razor
<WebGpuView Scene="_scene" OnAnnotationClick="a => _open = a">
    <AnnotationTemplate Context="note"><button class="hotspot">@note.Name</button></AnnotationTemplate>
</WebGpuView>
@code {
    // KHR_materials_variants from the glTF (or MeshPrimitive.VariantMappings built in code).
    void Colour(string name) => _scene!.SelectVariant(name);        // or SelectVariant(index), ResetVariant()
    void AddHotspot(RayHit hit) { _scene!.Annotations.Add(Annotation.FromHit("Sole", hit)); StateHasChanged(); }
}
```

- **Variants.** `Scene.MaterialVariants` lists the names; `SelectVariant` only reassigns `MeshPrimitive.Material`
  (`DefaultMaterial` remembers the asset's own; `GltfWriter` writes it and the mappings). The renderer keeps every
  variant's materials and textures resident from the load, so a switch uploads nothing, resends no object and the
  frames after it allocate nothing (`WebGpuVariantTests`). Viewer: `variant=<name|index>`.
- **Annotations.** `new Annotation(name, localPosition, node, localNormal)` or `Annotation.FromHit(name, hit)` (from
  `renderer.Pick` or `scene.Raycast`), added to `Scene.Annotations`. `AnnotationLayout` (core) projects them every
  frame: a normal hides an anchor that faces away (a dot product), and `Occlude` runs `Scene.IsOccluded` (an
  allocation-free segment test, bind pose for skinned meshes, blended and transmissive materials do not occlude) only
  when the camera or the anchor moved, `OcclusionTestsPerFrame` (2) at a time; `Invalidate()` after other geometry
  moves. `<WebGpuView AnnotationTemplate>` renders the HTML once; the executor moves it (`translate`, `data-visible`,
  `data-state`, opacity `--sg-annotation-hidden-opacity`). Nothing is rendered or computed without a template and
  annotations. Re-render the view after changing the list. Desktop: call `AnnotationLayout.Update(scene,
  camera.View, camera.Projection(aspect))` and draw the placements yourself. Viewer: `annotations=1`.

## 2. Telemetry

Runnable examples: [docs/examples/TELEMETRY-AND-DEBUGGING.md](../../docs/examples/TELEMETRY-AND-DEBUGGING.md) (viewer page
`/example/telemetry` and the native console `samples/Sufficit.Graphics.Telemetry` with OpenTelemetry).

| Source | What it gives | How |
|---|---|---|
| `await renderer.StatsAsync()` → `WebGpuStats` | `Adapter`, `Fps`, `Draws`, `Instances` (after culling), `FrameBytes` (packet size), `UpdatedObjects` (slots re-sent), `CSharpMs` (C# frame build), `FrameMs` (the same measured inside .NET, synchronous frames only), `AsyncFrames` (frames that had to wait for an upload or callback), `EncodeMs` (JS upload and encode), `Resident` and `Released` (GPU meshes, materials and textures held, and freed since the load), `Memory` | Poll about once a second, not every frame. |
| `WebGpuStats.GpuMs`, `Passes` (also `NativeRenderer.GpuMs`, `Passes`, `GpuTimingSupported`) | GPU time per frame, summed per `RenderPassKind`: the browser averages its last 32 measured frames, native reports the last one (`PassTiming`: kind, count, ms) | Set `WebGpuViewOptions.GpuTiming` / `NativeRendererOptions.GpuTiming`; null without `timestamp-query`. Results come a few frames late and never stall. Chrome rounds to 100 µs without `--enable-webgpu-developer-features`; Dawn natively quantises to 65.5 µs. |
| `renderer.Memory` → `GpuMemory` (also `NativeRenderer.Memory`) | Estimated bytes of `Textures` (RGBA8 with mips; KTX2 as 16-byte blocks), `Meshes` (104 B per vertex plus 32-bit indices), `Buffers`, `RenderTargets` (at the last frame size), `ShadowMaps` (only the arrays in use: allocated on first use, released when turned off or idle for 120 frames), `Environment`, and `Total` | Computed in C# from headers and sizes, no JS call; a lower bound (drivers pad). DamagedHelmet at 640×440: 107 MiB of textures, 164 MiB in total with the default sun (32 MiB of cascades), 132 MiB with the fidelity preset. |
| `renderer.PipelineCompilations` (also `NativeRenderer`) → `PipelineCompilation` | The last scene pipeline compilations: shader-feature variant, pipeline count, ms, and whether it compiled in the background while frames kept drawing; histogram `graphics.pipelines.compile` | Read after turning on a light or a debug view. The first frame of a load compiles before drawing; later variants never block a frame in the browser or a window. |
| `<WebGpuDiagnostics Renderer="r" />` | One line (fps, draws, C#/JS/GPU ms, KiB/frame, MiB, error count); expanded: adapter, resources, GPU ms per pass, memory per category, the last pipeline compilation, the last diagnostics, a debug-view picker and cost toggles (shadows, SSAO, bloom, fog) | Opt-in Blazor component, polls `StatsAsync` at `Interval` (1 s); nothing runs without it. Viewer: `stats=1` (collapsed) or `stats=open`. |
| `<SceneInspector Renderer="r" />` | The scene as a tree (visibility toggles, local transform as translation, XYZ Euler degrees and scale, world position, instances, lights, primitives with triangles and attributes), materials (factors, editable metallic and roughness, texture slots with size and format), lights, variant buttons and annotations | Opt-in Blazor component; a click on the canvas selects through `Picked` and highlights the parts with an emissive `Material.Clone()` (put back on clear or dispose, and never over a variant chosen meanwhile). It never polls: `↻` reads the scene again. Viewer: `inspector=1`. |
| Viewer status line | The same numbers (with `GPU n ms (pass ms, ...)`), `shadow maps n drawn, m cached`, plus `IBL ready` when the requested HDR is in use and the latest diagnostic | `samples/Sufficit.Graphics.Viewer`. Scripts wait for `IBL ready`, `[1-9] draws` and `fps`. |
| `node tools/bench/gpu-bench.mjs <wwwroot> --gpu real\|swiftshader [--uncapped] [--precise] [--seconds N] [--shots dir]` | A Markdown table of fps, C#/JS ms, GPU ms and GPU ms per pass per scenario (forest, lake, night, helmet, many lights) | Run `npm ci --prefix tests/visual` first. Check `uptime`, because a load above about 20 (a Render Fidelity run, for example) invalidates the numbers. |
| `await renderer.ReadPixelsAsync(region, source)` → `FramePixels` (also `NativeRenderer.ReadPixels`, `PostPixelsAsync` in a worker, `DownloadPixelsAsync`) | The next drawn frame as on screen (`PixelSource.Output`, RGBA8, canvas size) or the linear HDR scene (`LinearScene`, RGBA16F, render size), whole or a `PixelRegion`; `GetPixel`, `Average`, `EncodePng`, `ToImage` | The copy goes into that frame's command encoder only while a request is pending; the first `Output` request reconfigures the canvas with `COPY_SRC`. Both executors return the same bytes (header + padded rows, `PixelReadback.Unpack` swaps a BGRA canvas). Overlay "Frame PNG" button; CLI `render ... --region x,y,w,h --linear file.png`; viewer `readback=1` + `tests/visual/readback.mjs`. |
| `node tools/bench/gpu-capture.mjs <wwwroot> <out> [--gpu real\|swiftshader]` | One PNG per visual scenario, copied from the canvas texture on the GPU, and its difference from the golden | Use it where page screenshots of the canvas are black (servers without a display). |
| `tests/Sufficit.Graphics.Tests/WebGpu/FramePacket/FrameBenchmarkTests.cs` | C# build time, allocations and packet size per frame, without a GPU | `dotnet test -c Release --filter Category=Benchmark` |
| Effective scene and canvas dimensions | Subscribe to `WebGpuView.OnRenderScaleChanged` or `renderer.RenderScaleChanged`. A late subscriber receives the current dimensions with reason `Initial`. | [Event example](../../docs/examples/TELEMETRY-AND-DEBUGGING.md#applied-render-scale) |
| .NET metrics and traces, `Sufficit.Graphics` (`GraphicsTelemetry.Name`) | Histograms `graphics.frame.build` and `graphics.frame.gpu` (ms), counters `graphics.packet.bytes`, `graphics.uploads.bytes`, `graphics.diagnostics` (tag `code`); observable gauges `graphics.memory.resident` (bytes, the `Memory` estimate), `graphics.draws` and `graphics.instances` per live renderer (tags `renderer` = `browser`/`native` and `renderer.id`, evaluated only when collected); activities for load, upload, environment preparation, native render, KTX2 transcode, glTF read, Draco and meshopt decode | `dotnet-counters monitor --counters Sufficit.Graphics`, or OpenTelemetry `AddMeter`/`AddSource("Sufficit.Graphics")`. Works on Blazor Server and natively; nothing is recorded without a listener. |
| `PacketReader` (tests) | Decodes a frame packet section by section | Use it to assert what C# sent: counts, header words, globals. |

**What healthy looks like:**
- **Packet size.** A steady scene sends a few KiB per frame and `UpdatedObjects` is 0. The packet grows only while
  things move: the camera resends the light clusters, about 30 KiB.
- **C# build time.** `CSharpMs` is far below the frame budget. Numbers from 2026-11-29 on interpreted WASM: 6 ms for
  68 lights, 16 ms for 260 lights. AOT builds are faster.
- **Throughput on the AMD RDNA 2 integrated GPU, 1280×720.** Clustered lighting with 260 lights runs at 38 fps (opaque
  10 ms) since the shader specialisation of C21 (26–28 fps before); DamagedHelmet 125 fps, forest of 2,000 trees 119.
  The same scenes run at about 1 fps on SwiftShader, so never judge performance on SwiftShader.
- **Throughput on a discrete NVIDIA RTX 3050, 1280×720 (AOT, `a6c2ed0`).** Every scenario holds 60 fps; without the
  frame limit: forest 163, night 164, 260 lights 499, DamagedHelmet 289. The forest is bound by C# (5.9 ms), not the
  GPU. Details in `docs/activities/202611301442-market-evaluation.md`.
- **Throughput on a phone (Galaxy A51, Mali-G72 MP3, Chrome 158, full-screen canvas at the default pixel ratio cap of 2,
  822x1300, a warm phone).** DamagedHelmet 13 fps (GPU 71 ms: opaque 36, ambient occlusion 14 at half resolution,
  output 9), forest of 20 trees 15 fps, the 8-light demo 9 fps (opaque 78). Before C21 the opaque pass alone took 1 to
  2 s; before C22 full-resolution SSAO cost 55 to 60 ms in the output pass (helmet 10 fps). `ao=0` gives the helmet
  16 fps, `aoq=low` 14. A cool phone runs the same scenes about 1.5 times faster: compare builds interleaved. On a tiler the
  timestamps of adjacent passes overlap (cascade shadows and opaque trade milliseconds from sample to sample): compare
  their sum. Since C23 the mobile profile and dynamic resolution hold the helmet at about 30 fps (see C23 in the plan);
  since C24 the canvas follows the render scale down to a ratio of 1 and the helmet runs at 37 to 40 fps (forest 48, lights 15).

## 3. Debugging

Work from the outside in.

1. **Nothing shows.**
   - Read `OnUnavailable`: `WebGpuAvailability.Reason` is `InsecureContext` (serve over HTTPS or localhost),
     `NotSupported`, `NoAdapter` (driver, blocklist or flag) or `Failed` (see `Detail`).
   - `WebGpuRenderer.ProbeAsync(js)` checks the same thing without creating a renderer.
   - On the maintainer's Linux Chrome there is no adapter by default. Use the headless flags below, or the real-GPU
     flags of `tools/bench/gpu-bench.mjs`: `--enable-unsafe-webgpu --enable-features=Vulkan --use-vulkan=native
     --use-angle=vulkan --disable-vulkan-surface --ignore-gpu-blocklist`.
   - **Read the adapter before trusting a number.** On NVIDIA, without `--use-vulkan=native`, WebGPU gets SwiftShader
     while the page still reports 60 fps.
2. **Read the diagnostics.** `WebGpuRenderer.Diagnostic` (event), `Diagnostics` (the last 64 distinct ones with
   counts), `<WebGpuView OnDiagnostic>` and natively `NativeRenderer.Diagnostic`/`Diagnostics` report a
   `WebGpuDiagnostic` with a stable `WebGpuDiagnosticCode`:
   - `ShaderCompilation` (`getCompilationInfo` of every module; `Detail` names it, e.g. `WGSL water error 244:62 ...`);
   - `Validation`, `OutOfMemory`, `Internal` (browser: `uncapturederror`; native: Dawn error scopes);
   - `DeviceLost` (`Detail` is the reason; a device destroyed by dispose is not reported);
   - `TextureDecodeFailed` (`ResourceId` is the texture id, `Detail` the MIME type; the texture is drawn white),
     `Ktx2Unavailable` (native renderer without `UseKtx2()`);
   - `FrameFailed`, `EnvironmentFailed` (the previous lighting stays), `SyncFramesUnavailable`;
   - `MemoryBudgetExceeded` (the `MemoryBudget` option of the view or native options; once per crossing);
   - `TextureTooLarge` (warning, `ResourceId` the texture): above the device's `maxTextureDimension2D` (8192 unless the
     device allows more), C# halves encoded images until they fit (the browser resizes while decoding, the native
     executor box-filters) and replaces KTX2 files with a white texel; the memory estimate counts the uploaded size;
   - `DeviceRecovering`, `DeviceRestored`, `DeviceRecoveryFailed`: after `DeviceLost` both renderers recreate the device
     and upload everything again (`DeviceRecoveryAttempts`, 3). Force it in the browser with
     `window.__sufficitGraphicsWebGpu.loseDevice()`; natively the GPU test uses the internal `NativeRenderer.LoseDevice()`;
   - `UnsupportedExtension` (warning) and `AssetInfo` (info), from `Scene.LoadNotes` on load: ignored or required
     extensions, derived normals or tangents, KTX2 images, decoded Draco or meshopt. "Why does my model look different"
     starts here; `sufficit-graphics inspect <file>` prints the same notes.

   The executor only reports raw facts; C# words them (`BrowserDiagnosticFacts`, `NativeDiagnosticFacts`). Repeats are
   raised once and counted. The browser console still has the same lines, and the viewer logs every diagnostic.
   `NativeRenderer.Messages` is their text. Any WGSL message is a bug: `WgslSourceTests` must catch it next time. They
   already check reserved words, balanced braces and reversed constant `smoothstep` edges.
3. **Capture headless.** Use the flags `--enable-unsafe-webgpu --enable-features=Vulkan --use-vulkan=swiftshader
   --use-webgpu-adapter=swiftshader --use-angle=swiftshader --enable-unsafe-swiftshader`. Without the ANGLE flags the
   device can be lost.
   - Serve `publish/wwwroot` and drive the viewer with query options: `demo=`, `model=`, `env=`, `preset=fidelity`,
     `embed=1` (canvas only), `bg=r,g,b`, `still=1` (rest pose), `tonemap=`, `exposure=`, and a fixed camera with
     `radius`, `fov`, `elev`, `azim`, `tx`, `ty` and `tz`. The full list is in AGENTS.md.
   - Capture a page clip of the canvas, not an element screenshot: slow SwiftShader frames never pass Playwright's
     stability wait.
4. **Wrong image.** Compare against references before reading shaders.
   - **Debug views first.** `renderer.Lighting.DebugView` (viewer `debug=`, or the overlay's picker) shows one channel:
     `BaseColor`, `Alpha`, `Metallic`, `Roughness`, `Occlusion`, `Emissive`, `ShadingNormal`, `GeometryNormal`, `Tangent`,
     `Bitangent`, `Uv0`, `Uv1` (raw values, no tone mapping, fog, SSAO or bloom; colours sRGB-encoded), `DirectOnly` and
     `IblOnly` (tone mapped as usual), `ShadowCascades` (red, green, blue, yellow from near to far, darkened in shadow) and
     `LightClusters` (lights per cluster, dark blue none to red 16+), `Wireframe` (triangle edges over grey faces, from
     barycentric corners: the meshes are uploaded again without shared vertices while it is on) and `Overdraw` (surfaces
     shaded per pixel, dark blue one to red eight or more: every pipeline is recreated additive without depth test while it
     is on). Switching to or from the last two reloads the scene's GPU resources (about a load's time), never per frame.
     Names match the glTF Sample Renderer's debug outputs, so a channel can be compared with the reference viewer. Water
     and rain keep their shading. CLI: `render ... --debug <view>`.
   - **Our goldens.** Run `tests/visual/fetch-models.sh <wwwroot>`, then `node tests/visual/run.mjs <wwwroot>`. Actual
     and diff images go to `tests/visual/output/`. Use `--update` only for intended changes, after looking at them.
   - **Khronos references.** `tools/fidelity/render.mjs` renders one scenario, `render-all.mjs` renders all of them in
     parallel, and `score.mjs` gives RMS dB against Cycles and the other engines. Results are in
     `docs/FIDELITY-RESULTS.md`.
   - **Compare channel means.** Means against Cycles separate a lighting fault (all channels off by one factor) from a
     colour or tone fault (strong channels right, weak channels wrong).
   - **Isolate with physics.** Light an albedo-0.8 box with a known HDR and predict each face from the HDR's
     irradiance. Our faces once all matched the neutral studio, which exposed an environment that was never uploaded.
   - **Native renderer.** `sufficit-graphics render <model|demo:...> out.png --compare golden.png` renders offscreen and
     diffs against a golden; read `NativeRenderer.Messages` for Dawn validation errors.
5. **Capture a frame.** Turn on `Labels` in the options: objects are named (`texture 3 <name>`, `pipeline 2 (...)`) and
   passes sit in one debug group per kind, in validation messages and captures. Natively,
   `NativeRendererOptions.RenderDocLibrary` (or launching from RenderDoc) and `renderer.CaptureNextFrame(prefix, out
   reason)` write a `.rdc` (`renderer.LastCapture`); the CLI has `render ... --capture <prefix> --renderdoc <lib>`. From
   RenderDoc's release archive on Linux, register its layer with `VK_ADD_IMPLICIT_LAYER_PATH` pointing at a copy of
   `etc/vulkan/implicit_layer.d/renderdoc_capture.json` whose `library_path` is the extracted `librenderdoc.so`. In the
   browser use the WebGPU Inspector extension, or RenderDoc on Chrome started with `--disable-gpu-sandbox`.
6. **Reproduce a user's frame without their app.** A frame capture (`.sgcap`, `FrameCapture`) holds everything the
   executor received: the resources and environment it already had when recording started (rebuilt from
   `GpuResources`), every executor call after that, and N frame packets (the first with every object slot). Browser:
   `await renderer.CaptureAsync(frames)` or `DownloadCaptureAsync(frames, "name.sgcap")`, or the overlay's
   "Download .sgcap" button (`<WebGpuDiagnostics>` expanded). Native: `renderer.CaptureAsync(frames)` completes during
   the next N `Render`/`Present` calls; the CLI has `render ... --sgcap file.sgcap`. Replay headless with
   `nativeRenderer.Replay(capture)` (its own executor; the loaded scene is untouched) or `sufficit-graphics replay
   file.sgcap out.png [--compare golden.png]`, so the frame becomes a GPU test on lavapipe. Format version 3 (C26) also
   records the shader module variant decided at creation (`FrameCapture.LocalShadowTaps`, `HalfPrecision`, besides
   `SampleCount`), and the replay compiles the same modules (f16 only on a device with `shader-f16`, else a warning);
   version 2 files still load as 16 taps, f32. Files with 8 or 16 fog steps use version 4 and record
   `FrameCapture.FogSteps`. The default still writes version 3, and versions 2 and 3 replay with 32 fog steps. A new creation-time WGSL choice must be added to the header too. A renderer only holds a
   recorder while a capture is pending. A capture belongs to one library version (the packet layout is not frozen).
7. **Iterate on WGSL without restarting.** `WgslSources` names the modules (`scene`, `mipmap`, `output`, `equirect`,
   `prefilter`, `water`, `rain`, `bloom`), `Get`s the built-in source, `Export`s them as `<name>.wgsl` files and `Read`s a
   directory back. `NativeRenderer.ReloadShaders(sources)` and `WebGpuRenderer.ReloadShadersAsync(sources)` recreate the
   executor on the same device with those modules (missing names keep the built-in source, null restores all) and
   upload everything again, as after a lost device; compiler errors arrive as `ShaderCompilation` diagnostics with the
   module, line and column. Overrides must keep the bindings and entry points the executors use: a module whose entry
   point stops using a binding changes its derived layout and the executor's bind groups fail validation, and `output`
   and `water` differ with the sample count (export with the renderer's: `--samples 1|4`). The scene module must keep the `features` and
   `alphaToCoverage` overrides: the executors set them on every scene pipeline. Tools:
   `sufficit-graphics shaders <dir>` exports, `render ... --shaders <dir>` renders with them, the desktop sample's
   `--shaders <dir>` exports (keeping edits), watches and reloads on save, and the viewer's `shaders=<url>` polls
   `<url>/<name>.wgsl` every two seconds. Edit the exported files, not `WgslShaders*.cs` under `dotnet watch`: composed
   sources are cached (`field ??=`), so a Hot Reload of the C# constants does not change what `Get` returns.
8. **Packet problems.** Symptoms are garbage geometry, flicker or a frame that goes stale after `clear()`.
   - The packet is self-describing: every size is in the header, and JS must never hard-code a layout constant.
   - When a section changes, update `FrameBuilder.Build`'s header documentation, `PacketReader`, and both executors:
     JS and `Sufficit.Graphics.WebGpu.Native` in the same commit.
   - The executor asks for a `full` packet after a dropped frame or a new buffer.
   - Passes come from the pass graph at the end of the packet (`PassGraph`; `PacketReader.Passes` decodes it). A pass
     missing, out of order or drawing the wrong slice is a C# bug in `PassGraph.Build`, not an executor bug.
   - `PacketGoldenTests` pins every packet of `PacketScenarios`; a refactor must keep it green.
9. **Slow on a phone or another tile-based GPU.** Read per-pass GPU time first (`GpuTiming`; the viewer's status line).
   Drive the phone's Chrome over CDP (`adb forward tcp:9333 localabstract:chrome_devtools_remote`, then
   `puppeteer.connect`) and the viewer through `adb reverse` (localhost is a secure context). Compare against the device's
   own floor with a trivial full-screen shader (a Mali-G72 shades a constant colour at 1.6 ns per pixel and 20 texture
   samples at 13 ns). Then bisect the shader by hot reload: export with `sufficit-graphics shaders <dir>`, serve edited
   copies next to the viewer and load `shaders=<url>`; return a constant at the top of `fs`, then add stages back. Code
   that never runs counts: Mali sizes registers for the largest path, so remove a path (`for (...; k < 0u; ...)`) rather
   than trusting a runtime branch, and check that every optional path sits behind a `ShaderFeatures` bit. A `discard`
   anywhere in a pipeline turns off early depth testing there. `dpr=` caps the pixel ratio (`MaxPixelRatio`, default 2).
   C21 in `docs/activities/202612010100-mobile-performance.md` has the measured table. Ambient occlusion has its own
   pass (`ambient occlusion` in the timings): `aoq=` picks `AmbientOcclusionQuality` (`Automatic` halves it on mobile adapters, recognised from the
   adapter description by `OcclusionSettings.IsMobileAdapter`). A hitch when a light or a debug view turns on is a
   pipeline compile: `PipelineCompilations` (overlay row "Pipelines") says how long and whether it ran in the background.
   Shader edits through `shaders=` change the WGSL, so Chrome's pipeline cache misses: use a unique comment in the
   module to measure a cold compile (C22). Quality experiments: `device=desktop|mobile`, `f16=0|1`, `dynres=0|<ms>`, `minratio=`,
   `shadowsize=`, `msaa=`, `dpr=`, and for local lights (C25) `taps=4|16`, `sshadows=`, `pshadows=`, `sshadowsize=`,
`pshadowsize=` (these also set the mobile caps), `maxlights=`, `shadowcache=0`, `minscale=`, and for animated casters (C32)
`cascadeinterval=`, `lightstep=`, `dynshadow=`, and for a moving sun (C33) `skyq=`, `skyangle=`, `skyinterval=`,
`skybudget=` (`sky ... ms/frame` in the status line is its C# per frame). Compare builds at a fixed
resolution (`dynres=0&dpr=1`): the dynamic-resolution controller sometimes holds a larger size for a while after a step it
judged useless. On a tiler the shadow passes' timestamps overlap the opaque pass, so judge caching by the GPU frame and the
frame rate, not by the missing shadow rows. A light limit that drops comparable lights leaves visible cluster edges
(4 per pixel did in the lights demo; 8 did not). Where the opaque pass goes on the A51 (C23 bisect): shadow lookups about a third, the
   BRDF and image-based lighting (mostly its three texture samples) another third; f16 arithmetic does not help there.
10. **Crashes only in Release.** This is the .NET 10 on-stack-replacement JIT bug: keep structs returned by calls in
   locals, and mark per-frame hot paths `[MethodImpl(MethodImplOptions.AggressiveOptimization)]`. Always run
   `dotnet test` in Debug and Release.
11. **Reproduce in a test.** Pick the tier from `tests/README.md`: pure C# decisions (packet, lighting, shaders) go in
   the unit tier with `PacketReader` and `TestScenes`; executor and Dawn problems go in `Native/` with
   `NativeGpu.Create` and `[Trait(TestCategory.Name, TestCategory.Gpu)]`. A GPU test that skips says what is missing;
   run it with `SUFFICIT_GRAPHICS_REQUIRE_GPU=1` (and on Linux `LD_LIBRARY_PATH` pointing at libc++ and libunwind) so a
   missing adapter fails instead of passing silently. `tests/coverage.sh gpu` shows which executor paths ran.

### Bugs this checklist found (2026-11-29), and their tells

| Symptom | Cause |
|---|---|
| Every HDR lit the model the same way | The environment was assigned after `LoadAsync` and never uploaded (now synced per frame). |
| A dark studio rendered as bright fog | The RGBE decoder added half a step to each mantissa, so black pixels with an exponent became light. |
| The lake had no water | `smoothstep(0.5, 0.0, x)`: WGSL rejects reversed constant edges. |
| Big bright blobs on glossy curved surfaces that warp while orbiting | The default neutral studio used huge circular softboxes; it now uses compact rectangles with a smooth horizon (2026-11-30). |
| The image breaks after the window is resized, with `Destroyed texture ... used in a submit` every frame | `resize()` in the JS executor replaced the opaque scene copy but kept group 0, which binds it (2026-11-30). The visual tests now resize every scenario and fail on validation warnings. |
| A black frame in tiny canvases | Bloom asked for 6 mips below 64 px. |
| Saturated colours off against Cycles | The tone curve. The Cycles goldens are not a Blender view transform: the generator's `render.py` applies ACES (three.js fit) at 1/0.6, a 2.2 power and truncation to the linear EXR. The preset uses exactly that (`AcesGamma22`). Read the reference renderer's script before fitting curves. |
| DamagedHelmet 2 dB behind the other renderers, worst on the visor | No TANGENT attribute: the screen-derivative frame differs from MikkTSpace. The glTF reader now computes tangents (2026-11-30). |
| Rough dielectrics 15% brighter than Cycles in the lightroom | SH9 irradiance rings on contrasty studios. Diffuse now reads the roughness-1 prefiltered mip, kept at 16x16 texels with roughness-scaled samples. Found with a quad facing the camera and the exact irradiance integrated from the HDR in Python (2026-11-30). |
| MetalRoughSpheresNoTextures framed 10% small | The zero-radius scenario: the viewer kept the eye 1 mm from the target, 10% of that scene's distance (now 1e-6). |
| A "real GPU" benchmark on NVIDIA reported `google swiftshader` | Chrome needs `--use-vulkan=native` to give WebGPU the Vulkan adapter; ANGLE alone only moves compositing to the GPU. |
| A black canvas in every screenshot on the GPU server, with correct numbers | No DRM render node for the NVIDIA driver: the compositor cannot read the canvas. A clear to red read back red on the GPU. Capture with `gpu-capture.mjs`. |
