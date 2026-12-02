# Sky, crowds, vegetation and terrain (C27 to C31)

Period: 2026-12-01. Features asked for by Ultima's renderer plan that a visualiser also uses: procedural sky with sun
and moon, skinned crowds with labels in a worker, vegetation with GPU culling, the layered terrain material and its
mobile profile. Moved from `docs/PLAN-GRAPHICS.md` on 2026-12-02 when the plan was consolidated; the text is the
checkpoint record as written at the time (later checkpoints may supersede statements about then-current behaviour). The
active plan is [PLAN-GRAPHICS.md](../PLAN-GRAPHICS.md).

## Checkpoints

- [x] C27. Procedural sky, sun and moon, day and night (2026-12-01). `SceneLighting.Sky` (`Sky`) replaces the environment
  map while set; null (the default) changes nothing, and setting it back to null restores the previous lighting byte for byte.
  - Model choice. Hillaire 2020 ("A Scalable and Production Ready Sky and Atmosphere Rendering Technique"): Rayleigh and Mie
    scattering with exponential density, an absorbing ozone layer, a transmittance table (Bruneton's parameterisation) and his
    multiple-scattering table ψ_ms (isotropic, with the ground's bounce), over a 6360 km planet with a 100 km atmosphere. It is
    physically based, handles twilight and the earth's shadow (Preetham fails below about 5° of sun elevation and has no night;
    Hosek-Wilkie needs large fitted tables and also stops at the horizon), and its cost is all in C#: the sky is evaluated into
    a 48 x 24 sky-view table per light (elevation finer near the horizon, azimuth from the light finer near it; single Mie stored
    without its phase, applied exactly per direction so the halo stays round) and a 256 x 128 map, which goes through the
    ordinary environment upload as a 128-texel cube (`EnvironmentMap.CubeSize`, a quarter of the default prefilter work and of
    its memory: 1.0 MiB instead of 4.1). The background is therefore one cube sample per pixel, as the environment skybox was,
    and the image-based lighting follows the sky. No per-pixel atmosphere and no new pass on the GPU, so the executors need no
    new code (the environment pipelines are now compiled once per executor, JS and native, since the sky rebuilds the
    environment as the sun moves).
  - Sun and moon. `CelestialPositions`: a circular orbit on the ecliptic (obliquity 23.44°), local solar time, latitude, day of
    year and a north angle (north -Z, east +X by default), about a degree for the sun; the moon sits `MoonPhase` x 360° east of
    the sun on the ecliptic, so its lit side faces the sun; the star field turns about the pole by the sidereal angle.
    `SunDirection`/`MoonDirection` override them. Presets `Noon`, `Morning`, `Sunset` (3.2° of elevation at 40° N in June),
    `Dusk` (civil twilight), `Night` (full moon at 25°), `Sky.Preset(name)`.
  - Light. The default sun becomes `SunIlluminance` (2.6, about the old default sun at noon) times the transmittance towards
    the sun (2.44, 2.25, 1.97 at noon; 1.14, 0.40, 0.06 at 3°), with the earth's shadow smoothed over the sun's size; below
    -3° of sun elevation the key light is the moon (`MoonIlluminance` 0.05 times the Lambert-sphere phase law and the
    transmittance, tinted `MoonColor`), fading in until -9°, so the switch happens where both are zero. With a sky the key
    light stays lit when the scene only has point and spot lights (lanterns); a scene directional light still replaces it.
    `AdaptExposure` multiplies `Exposure` by (ground illuminance under a 70° sun / ground illuminance now)^0.6, from 1 to
    `MaxExposureBoost` (16): 1 at noon, 7.3 at the sunset preset, 16 at night. Every term depends only on the sun and moon
    positions (a 32-entry table of sky irradiance per light elevation), so it changes smoothly.
  - Background. The output pass's skybox branch adds, behind a uniform `sky` word: the sun disc with limb darkening, the moon as
    a sphere lit from the sun's direction (so its phase follows the sun; drawn at a readable brightness, 1.5 times the moon's
    illuminance, not its physical radiance) and opaque to the stars, and stars hashed on a 96-cell grid of the celestial
    sphere (one cell in 25, sized by the angle between neighbouring pixels, faded by the sun's depth below the horizon and near
    the horizon). They are not in the map: they would blur in the cube, and the sun's beam is already the directional light.
    Fog and the other weather run on top unchanged (the volumetric pass reads the sky's key light and the generated SH).
  - Update policy. The map is generated again when the sun (until 20° below the horizon) or, at night, the moon moved
    `EnvironmentUpdateAngle` (1°), or an atmosphere setting changed, at most once per `EnvironmentUpdateInterval` (0.5 s of frame
    time). A generation is resumable and spread over frames within `GenerationBudget` (2 ms of C# per frame; units of one ray
    march or one map row); the previous map stays meanwhile. The half-float texels and the SH9 of the upload are produced row by
    row too (`EnvironmentUpload.Remember`), so the upload itself costs no C# when the map completes. The first map of a sky,
    the first frame of a load and offscreen native renders (`NativeRenderer.Render`, which must return the exact frame) generate
    at once. The atmosphere tables are built once per haze and ground albedo (the last four are kept). Steady and slowly moving
    skies allocate nothing per frame (`SkyTests`).
  - Telemetry and options. `WebGpuStats.SkyEnvironments` and `SkyGenerationMs` (C# time of the last map), the activity
    `graphics.sky.generate`, the viewer status `sky h, n env, x ms`. Globals gain 24 words (`sky`: sun, moon, discs, stars,
    pole). Viewer and CLI: `sky=noon|morning|sunset|dusk|night|<hours>`, `lat=`, `day=`, `haze=`, `moonphase=`, `stars=`,
    `adapt=0`, `skybg=0`; the viewer's `daycycle=<seconds per day>` runs the clock.
  - Desktop (native CLI, AMD RDNA 2 integrated, RADV, 1280x720, forest of 20 trees looking at the sunset): output pass 0.98 ms
    with the environment skybox, 1.11 ms with the sky at sunset, 1.18 ms at night (discs and stars on background pixels); the
    rest of the frame unchanged. C# per generation (Release, a loaded machine): 6 ms for the sky-view table, 5 ms for the map,
    11 to 12 ms in total; atmosphere tables 33 to 40 ms once; a steady frame 0.7 µs.
  - Phone (Galaxy A51, Mali-G72 MP3, Chrome 158, CDP over `adb`, 411x650 fixed with `dynres=0&dpr=1`, interpreted WebAssembly
    publish): main (`05eedcf`) against C27/C30 interleaved, two rounds of three samples: DamagedHelmet GPU 15.0 to 16.3 ms
    (output 1.51 to 1.70) against 14.9 to 16.3 (output 1.51 to 1.90); forest of 20 trees 11.4 to 14.4 (output 1.64 to 2.03)
    against 13.4 to 14.4 (output 1.70 to 1.84): no measurable change without a sky. With the sky: output pass 2.56 to 2.82 ms
    with the environment skybox, 2.75 to 3.34 ms with the sky at sunset or night (the forest view is about half sky), all at
    57 to 60 fps. First generation on the phone (interpreted, done at once): 312 to 349 ms by day, 564 ms at night (two tables).
    Moving sun (`daycycle=`, a time-lapse far faster than a game day). First version (a generation step was a whole table row
    or eight map rows, the upload prepared in one go): a day in 120 s at 411x650 fixed held 42 to 54 fps with C# per frame
    7.6 to 21 ms (3.4 steady): the 2 ms budget overshot by a row per frame. Final version (one ray march or one map row per
    unit, half floats and SH9 written row by row, a later session on a warmer phone): C# per frame 6.8 to 10.7 ms against 3.7
    to 4.7 for a still sunset, 38 to 41 fps against 52 to 55, most of the difference being the cascades, which a moving sun
    redraws every frame (cascade shadow up to 5.6 ms x2, GPU 24 ms against 17). On interpreted WebAssembly a generation then
    totals 0.69 to 0.81 s of C# spread over about 9 s at 2 ms a frame, so in that time-lapse (3° a second) the image-based
    lighting lags the sun by up to about 25°; at a game's pace (a 24-minute day is 0.25° a second) the lag stays near the
    1° update angle, and an AOT build (the published viewer, Ultima) is several times faster.
  - Evidence: `SkyTests` (transmittance reddens towards the horizon and vanishes below it; the noon sky is blue and the horizon
    brighter, the sunset horizon warm towards the sun; the sky gives 8% of the noon ground illuminance and twilight fades; key
    light, colour and exposure at noon, sunset and night, a moonless night at the cap; the Lambert phase law; the throttle;
    generation spread over 1280 one-unit frames with the old map kept, an exact frame finishing it; the prepared upload equal
    to `Prepare` byte for byte (SH within 1e-5); the map's sky and ground; zero allocations), `CelestialPositionsTests` (zenith
    sun at the equinox equator, sunrise east and sunset west, solstice noon at 90 - 40 + 23.44°, the southern hemisphere, the
    north angle, full and new moon, the pole and the sidereal day, the presets), `SkyBenchmarkTests`, `NativeSkyTests` on RADV
    (noon: blue zenith over a paler horizon; sunset towards the sun: a warm horizon and the white disc; night: a dark blue sky
    with 71 bright pixels of stars and moon; a box at noon and at 18.9 h warmer with exactly one more generation, none for the
    same time again; sky off gives the image of before byte for byte), visual regression scenarios `sky-noon`, `sky-sunset`
    and `sky-night` (goldens checked by eye: blue sky with a pale horizon; long shadows, orange horizon and the sun; moonlit
    forest with the moon and stars), the twelve older scenarios at a mean difference of 0.00. `PacketGoldenTests` regenerated
    once (every packet 96 bytes longer: the `sky` globals, zero without a sky). Fidelity: DamagedHelmet, ClearCoatCarPaint and
    DispersionTest with `--preset fidelity` render byte for byte the same PNG natively with `05eedcf` and this build, as the
    three fidelity-preset visual scenarios do in the browser.
  - Limitations: the IBL and the background lag the analytic sun by up to the update angle and the generation time; the map is
    256 x 128, so the sky near the sun is softer than the disc (the halo is exact per texel, not per pixel); the cube's
    roughness-1 mip is 8x8 (smooth skies only). Clouds, aerial perspective on distant geometry and an altitude other than 50 m
    are not modelled. On interpreted WebAssembly a generation costs 0.3 to 0.6 s of C# (spread over frames; AOT is several
    times faster), and the GPU prefilter of the 128 cube still runs in one frame. Ultima (checkpoint 6 of its renderer plan)
    can drive `Sky.TimeOfDay` from `WorldLighting` and drop its sky and ground tint.
- [x] C28. Skinned crowds and labels in a worker (2026-12-01). Ultima's renderer plan (checkpoint 5) needs many animated
  characters and their name labels in its rendering worker.
  - Instanced skinning. The renderer already batches every part sharing (pipeline, material, mesh) into one instanced draw,
    and each object entry carries its own joint offset, so what was missing was a palette per instance and a way to pose
    them without a node per joint. Core: `InstancePoses` (`NodeInstances.Poses`): one joint palette per instance in the mesh's
    space (`inverseBind * joint` relative to the mesh node, as `Skin.ComputeJointMatrices`), packed instance after instance,
    with `Bounds` enclosing every pose. `SkinnedCrowd` (Animation) takes a skinned template (mesh, skin, clips that animate its
    joint nodes, as read from glTF), maps each clip's channels to joint indices once, orders the joints parents first and
    evaluates poses straight into the palettes (`Place`, `Play`, `Evaluate`, `Update(dt, eye, viewProjection)`); its bounds
    come from sampling every clip, padded as the renderer pads a skinned node. `PartCollector` appends a crowd's whole
    palette block once per frame, so each instance keeps a fixed joint offset and an animated character standing still
    resends no object entry. GPU pose evaluation was not needed: C# stayed under a millisecond for 500 characters.
  - Level of detail. `CrowdLod`: poses every frame up to 15 m, every 2, 4, 8 frames past 15, 30, 60 m, every 8 frames outside
    the view (a sphere test against the view-projection; shadows of off-screen characters still move), staggered by index
    (`IsDue`). `AddLevel(mesh, fromDistance)` adds a simpler mesh with the same skin layout as a sibling node sharing the
    palettes; `NodeInstances.SetVisible` (new, per instance, honoured by the renderer, picking, bounds and occlusion) shows each
    character in one level. Culling per character is the existing per-part frustum culling.
  - Labels in a worker: HTML placed from C#, not text sprites. Sprites would need a glyph atlas (a font binary in the package,
    or `OffscreenCanvas` text that the native executor and captures cannot reproduce) and lose crisp text in any script, CSS,
    accessibility and clicks. Contract: `AnnotationBuffer` packs the count, x, y, depth and `AnnotationVisibility` per
    annotation and, new, the list's version (a hash of the annotations and their names) as the last word, so the Blazor
    overlay reads it unchanged. `WebGpuRenderer.SendAnnotations(target?)` makes the worker's executor post
    `{ sufficitGraphics: "annotation-names", renderer, version, names }` when the version changes and
    `{ sufficitGraphics: "annotations", renderer, version, data }` when a placement changes (nothing while the view stands
    still); the page calls `receiveAnnotations(worker, canvas, layer, { create })` from `sufficit-graphics-webgpu-annotations.js`.
    New export `AnnotationNames` and callback `OnAnnotationNames` serve the names; the host module exports `annotationTarget`.
  - Viewer: `demo=crowd&count=` (a procedural twelve-joint mannequin, `Mannequin`, walking in rings or waving, a simpler mesh
    past 30 m), `nodes=1` one node hierarchy and `AnimationPlayer` per character, `names=1` a label per character.
    `WebGpuRenderer.Aspect` (new) gives the frame's projection to view-dependent updates.
  - Desktop (`tools/bench/gpu-bench.mjs --gpu real --uncapped --only crowd`, AMD RDNA 2 integrated, 1280x720, AOT build,
    machine load 22 to 35, two runs agreeing within noise): crowd 50 / 200 / 500 characters: C# 0.2 / 0.4 to 0.5 / 0.7 ms,
    GPU 6.7 to 6.9 / 6.7 to 6.9 / 7.2 to 7.3 ms (cascade shadows 0.8 to 1.0 ms x3, opaque 1.9 to 2.2), 120 to 148 fps; as nodes:
    C# 0.3 to 0.4 / 1.7 to 1.8 / 3.6 to 3.9 ms, GPU 7.0 / 8.8 / 11.4 to 11.7 ms (cascade shadows 2.4 ms x3 and opaque 4.9 to 5.1
    at 500: no simpler mesh far away), 86 to 89 fps at 500. `CrowdBenchmarkTests` (C#, Release, the same busy machine): 500
    characters 0.41 ms per update and frame against 0.91 ms as nodes; packets carry every visible palette (381 KiB per frame
    at 500 twelve-joint characters).
  - Phone (Galaxy A51, Mali-G72, Chrome, CDP over `adb`, fixed 411x650, `dynres=0&dpr=1`, three samples each): crowd 50 / 200 /
    500: 48 to 52 / 49 to 51 / 34 to 35 fps, C# 2.9 to 3.2 / 5.4 to 5.7 / 9.3 to 10.4 ms, GPU 18 to 20 / 19 to 20 / 28 ms
    (cascade shadows 7 to 9 ms x2 at 50 and 200, 15 ms x2 at 500; one sample at 500 read 72 ms of cascades, the tiler's
    overlapping timestamps); as nodes 200 / 500: 26 to 27 / 15 fps, C# 17 to 19 / 35 to 37 ms, GPU 37 to 38 / 66 ms.
  - Evidence: `SkinnedCrowdTests` (palettes equal the joint matrices of a posed node hierarchy within 1e-5, packing, LOD
    intervals and staggering, far and out-of-view characters evaluated less often, mesh levels by distance, bounds and
    looping, picking in each character's pose and not hidden ones), `WebGpuCrowdTests` (one draw for 50 characters, each
    entry's joint offset at its palette, animation in place resends no object, levels and hidden instances, 200 characters
    with levels allocate 0 bytes per update and frame), `AnnotationBufferTests` (placements of crowd labels through the
    worker contract, the version changes only with the list, 300 walking labelled characters allocate nothing),
    `NativeCrowdTests` (24 characters as a crowd against 24 node hierarchies on RADV: mean difference 0.00001, no pixel
    off), `CrowdBenchmarkTests`, visual scenario `crowd`. The page side was checked with a fake DOM (names, placements,
    stale versions ignored); the worker path was not run end to end here (the viewer's worker option is checkpoint 4 of
    [worker hosting](202612021321-worker-hosting.md); done 2026-12-02: `demo=crowd&names=1&worker=1` places every label).
  - Limitations: palettes travel whole every frame (the level of detail saves evaluation, not bandwidth); no blending
    between clips in a crowd; label text comes from `Annotation.Name`; animated casters redraw the cascades every frame
    (the phone's largest cost with 500 characters).
- [x] C29. Vegetation at scale with GPU culling (2026-12-01). Ultima's checkpoint 8 (grass, lawn and canopy).
  - Decision in C#: `GpuInstanceSets` sends a node's instances to the GPU when the executor can (`RenderQuality.GpuCulling`:
    `WebGpuViewOptions.GpuCulling`, default true, and the adapter's `indirect-first-instance`; natively
    `NativeRendererOptions.GpuCulling`), the node asks for it (`NodeInstances.Culling = Gpu`) or is automatic with at least
    `GpuCullingThreshold` (4,096) instances, and nothing needs the CPU path (no skin, poses or morph targets, triangle lists,
    no blended or transmissive material). Smaller sets stay draw items. One set per (node, primitive, chunk of 2^20).
  - Data: each instance's world matrix (12 floats) in one shared record buffer, uploaded in runs of at most 131,072 per frame
    and again when the node or its instances move or change visibility (old records draw meanwhile); a full packet uploads
    everything again and the executors ask for one when they recreate the buffer. Per frame: header words 46 to 51 (sets,
    entry size, argument records, instance buffer size, record capacity, upload runs) and, after the pass graph, 32-word set
    entries, 5-word `drawIndexedIndirect` records and the upload runs. Each set's main and shadow lists have regions after
    the instance list C# builds.
  - The pass: pass graph operation `Cull` (`RenderPassKind.Culling`), first, one dispatch per set of the `cull` module (new in
    `WgslSources`): hidden (zero scale) and beyond `NodeInstances.DrawDistance` (from the instance's origin) are dropped,
    the main list keeps a sphere inside the camera frustum, the shadow list one within `SceneLighting.ShadowDistance` (the
    conservative variant, drawn by every shadow pass); each survivor takes `atomicAdd` of its list's instance count and
    writes `0x80000000 | set << 20 | instance` into the instance list. The scene shader's `instanceObject` (all vertex entry
    points) recognises that entry and builds the model from the record, the normal matrix from its cofactors, the fade
    (`NodeInstances.FadeDistance`, a smoothstep to 0 at the draw distance, `cullFade` = `NodeInstances.Fade`) and the
    wind base and height from the plant box through the instance; the CPU path does the same in `PartCollector`
    (instances now bend from their own base, keyed by root and instance). Draw entries with instance count 0xFFFFFFFF are
    indirect. Shadow map caching redraws layers with GPU casters when records upload, the camera moves or the wind sways them.
  - Executors: `sufficit-graphics-webgpu-culling.js` and `NativeExecutor.Culling.cs` (bindings 17 and 18 of group 0, the
    compute pipeline and its group, indirect draws in the main and shadow lists, the compute pass timed like the others);
    the device asks for `indirect-first-instance`. Without it (or with the option off) every set is drawn by the CPU path.
  - Viewer `demo=meadow&count=` (`MeadowDemo`: 18-triangle grass clumps with wind, 60 m draw distance and 15 m fade, one tree
    per 800 clumps), `culling=cpu|gpu`; the status line adds `n GPU-culled`, `WebGpuStats.GpuCulledInstances` and
    `NativeRenderer.GpuCulledInstances` report it, `GpuMemoryEstimator` counts the records.
  - Desktop (same bench, `--only meadow`, load 15 to 16): 100k / 300k / 1M clumps: 71 / 68 / 61 to 62 fps, C# 0.2 / 0.4 / 0.9 to
    1.0 ms, GPU 13.9 / 14.0 / 15.3 to 15.5 ms with culling 0.09 / 0.25 / 0.8 to 1.0 ms (opaque 8.4 to 9.0: grass overdraw
    within 60 m; shadow maps cached while nothing moves); 1M with `wind=5`: 43 fps, cascades redrawn every frame (7.6 ms x3).
    CPU path: 100k / 300k: 31 / 20 fps, C# 32 / 53 ms.
  - Phone (same method as C28): 20k / 50k / 100k clumps GPU-culled: 23 / 26 / 18 fps, C# 2.5 to 2.9 / 3.1 to 3.4 / 5.1 to
    5.7 ms, GPU 42 / 38 / 55 ms (culling 0.6 to 0.7 / 0.6 to 0.7 / 1.9 to 2.0 ms, the rest grass shading); CPU path 20k /
    50k: 11 / 5 fps with C# 86 / 179 ms. A phone meadow wants the 20k to 50k range and a shorter draw distance.
  - Evidence: `WebGpuCullingTests` (header words, set entry, argument records, regions after the instance list, upload runs
    and the first record, culling pass first in the graph, the decision and its threshold, uploads in runs and again after a
    move, a hidden instance or a full packet, the fade and draw distance on the CPU path, 20,000 GPU-culled clumps orbiting
    allocate 0 bytes per frame), `NativeGpuCullingTests` (a meadow culled on the GPU against the CPU path on RADV: mean
    difference 0.0009 levels, no pixel off by more than 24; with wind and the fade band 0.00; the culling pass is timed),
    `RenderQualityTests` (the feature decides, the fallback asks for no feature), visual scenario `meadow`.
    `PacketGoldenTests` regenerated: every packet 24 bytes longer (header words 46 to 51, zero), checked by building the
    goldens with the old header size, which matched byte for byte. With C28, after rebasing on C27 and C30: unit tier 1154
    passed in Debug and Release (`FrameAllocationTests`, `TestCategoryTests`, `SourceLayoutTests` included), Gpu tier 70
    passed and 8 skipped (samples, Blender, RenderDoc) in Debug and Release on RADV; visual regression 18 of 18 at 0.00 (the
    new `crowd` and `meadow` goldens included); Render Fidelity DamagedHelmet, MetalRoughSpheres and TransmissionTest render
    byte for byte the same PNG with `main` (`b47a313`) and this build (SwiftShader, `tools/fidelity/render.mjs`).
  - Limitations: instance records are world matrices, so a moving GPU-culled node uploads all of them again; reflections
    (water) do not draw GPU-culled sets; the shadow list is a distance test, so every shadow pass draws all GPU casters within
    the shadow distance; instance counts drawn are known only on the GPU (`Instances` counts C#'s); a capture with sets needs
    `indirect-first-instance` where it is replayed.
- [x] C30. Layered terrain material (2026-12-01). `Material.Terrain` (`TerrainLayers`): a splat texture whose RGBA are the
  weights of up to four `TerrainLayer`s (base colour with height in alpha, normal map with a roughness multiplier in alpha,
  colour, roughness, metallic, repeats across `TEXCOORD_0`, height scale and offset), and an optional `HeightBlend` depth
  (within it the higher layer wins, so rock pokes through sand). A chunk sends a small splat and shares the layer textures,
  instead of a large texture composed on the CPU (Ultima's 512-texel ground per chunk, checkpoint 3 of its plan).
  - Packing. The layers ride in the texture slots the scene fragment shader samples anyway: base colours in core slots 0 to 3
    (they share the sampler of layer 0's base colour, so use repeat), the normal of layer 0 in core slot 4, those of layers 1
    to 3 in extension slots 5, 6 and 9, the splat in 12 (each with its own unit and sampler); the core "has" flags stay zero
    and the factors those slots feed are zero for a terrain material, so the standard paths leave the texels alone and the
    blend adds arithmetic, not samples (nine samples, the same as a material with five core and four extension maps). Each
    layer's repeats multiply its slots' transforms. Nine vec4 of terrain words follow the slot table in the material uniform
    (`MaterialBlock.TerrainTable`: count, height-blend depth, splat flag, base colour mask; per layer colour and roughness,
    metallic, normal scale, height scale and offset): 144 bytes more per material. Base colours upload as sRGB, normals and the
    splat as data. The blend is written for four layers without a loop or private array (the C25 rule for Mali) and sits
    behind the new `ShaderFeatures.Terrain` bit (`ShaderFeatureSet.Of`), so pipelines of other materials compile none of it;
    reflection pipelines, which keep every bit, check the terrain words at run time. No executor or packet change.
  - Scene model, not glTF: `GltfWriter` ignores `Terrain` (documented on `TerrainLayers`). `Image.FromRgba(w, h, rgba)` encodes
    procedural textures as PNG for it (the renderers upload encoded images).
  - Viewer `demo=terrain`: a hilly 2 x 2 chunk heightfield (64 x 64 quads per 32 m chunk), each chunk with a 32 x 32 splat
    computed from height and slope and one terrain material sharing four procedural 128-texel layers (sand, grass, rock with a
    height offset, dirt; height blend 0.25); `composed=1` bakes the same ground per chunk into a 512-texel base colour on the
    CPU with a standard material, for A/B. CLI `demo:terrain` (`--composed 1`).
  - Memory (`TerrainMaterialTests`, the estimator): the four chunks need 704 KiB of textures layered (eight shared layer maps
    and four splats, any number of chunks sharing the layer maps) against 5461 KiB composed.
  - Cost. Desktop (native CLI, AMD RDNA 2 integrated, 1280x720, the demo from above): opaque 6.0 ms layered against 3.6 ms
    composed. Phone (A51, 411x650 fixed, interleaved, two rounds): opaque 31.6 to 32.9 and 36.9 to 38.2 ms layered (21 to
    24 fps) against 14.8 to 14.9 and 16.5 to 19.7 ms composed (31 to 43 fps): on the Mali-G72 the nine samples and the normal
    blend of a full-screen terrain cost about twice a single composed texture, while the image is sharper (per-layer detail and
    normals at any distance instead of 16 texels per metre) and the memory a seventh. With the default dynamic resolution the
    layered demo ran at 9 to 14 fps in its first 20 s.
  - Evidence: `TerrainMaterialTests` (slots, units, repeats, terrain words and zero "has" flags for four layers; missing maps and
    a fifth layer; sRGB base colours and linear normals and splat; the feature bit only for terrain materials and the WGSL
    pieces; the memory comparison; steady terrain frames allocate 0 bytes), `NativeTerrainTests` on RADV (a quadrant splat puts
    red, green, blue and white where it says; one layer draws exactly like the standard material with the same texture (mean
    difference 0.000); height blending turns an even 50/50 mix (229, 229, 2) into the higher layer (81, 249, 81); the demo
    draws without diagnostics with the 16-tap, 4-tap and half-precision modules), visual regression scenario `terrain-layers`
    (golden checked by eye: grass slopes, a sand patch, rock ridges with dirt tops, height-blended edges). After rebasing on C28 and C29: unit tier 1155 passed in
    Debug and Release (`FrameAllocationTests`, `TestCategoryTests`, `SourceLayoutTests` included), Gpu tier 70 passed and 8
    skipped (Blender, RenderDoc, models) in Debug and Release on RADV, visual regression 18 of 18 at a mean difference of 0.00.
  - Limitations: four layers per draw; more kinds of ground need more materials (one per chunk). Unused layers of a material
    still bind white textures and are sampled. Layer textures' rotations do not turn the derivative tangent frame (it follows
    layer 2's UV), and the albedo maps share one sampler. On a phone the terrain path costs about twice the composed texture's
    opaque time; a mobile option that drops the normal maps or uses fewer layers was not measured.
- [x] C31. Mobile profile for the layered terrain material (2026-12-01). C30 left the layered terrain at about twice the
  cost of a composed texture on the phone. Same phone and method as C21 to C30 (Galaxy A51, Mali-G72 MP3 "arm bifrost",
  Chrome, CDP over `adb`, `demo=terrain` at 411x650 fixed with `dynres=0&dpr=1`, three samples per variant, variants
  interleaved; the phone throttles as it warms, so figures are from its hot, steady state, where the output pass reads
  2.4 to 2.6 ms against 1.6 to 1.8 ms cold).
  - Where the cost was (WGSL hot reload, `shaders=<url>`, edited copies of the exported scene module; anisotropy through a
    patched copy of the executor). GPU ms per frame, baseline 34 to 38 ms (20 to 30 fps), composed 23.1 to 23.4 ms (42 fps):

    | Experiment | GPU ms | What it buys |
    |---|---|---|
    | Sampler anisotropy 1, 2, 4 instead of 8 | 34.5 to 36.2, 34.5 to 38.0, 30.3 to 33.8 | nothing measurable: not the cost |
    | The eleven extension slots a terrain cannot use read 1 without their unit lookup | 28.0 to 28.3 | 7 to 9 ms, lossless |
    | The same, and the terrain's four extension slots sample their unit directly (no `switch`) | 27.0 to 27.7 | another 0.5 ms; not taken (the unit is material data) |
    | The same, without normal maps (four samples and the normal blend) | 23.8 to 24.4 | 3.5 ms |
    | The same, without height blending | 26.2 to 26.6 | 1 ms |
    | The same, two layers instead of four | 24.1 to 24.6 | 3 ms, but another ground: not a quality level |
    | The same, mip bias +1 on every sample | 26.7 to 26.9 | 0.7 ms for a blurrier ground: not taken |

    The largest cost was not the layers: a terrain material has extension textures (its splat and three normal maps), so
    its pipelines kept `F_EXTENSION_TEXTURES` and compiled the unit `switch` (five `textureSample` branches and a UV
    transform) for all fifteen extension slots, eleven of which a terrain can never use (C21's rule: a Mali sizes and
    schedules a shader for its largest path).
  - Changes, all in C#. (1) Lossless, every device: a terrain material no longer takes `ShaderFeatures.ExtensionTextures`;
    its splat is read by `extSampleTerrainSplat` (behind `F_TERRAIN`) and the normal maps of layers 1 to 3 by
    `extSampleTerrainNormal`, so the other eleven slots compile to the constant 1 they always read. (2) `TerrainQuality`,
    decided at creation by `RenderQualityDecision` like the rest of `RenderQuality`: `WebGpuViewOptions.TerrainQuality`
    (default `High`), `MobileQuality.TerrainQuality` (default `Medium`), `NativeRendererOptions.TerrainQuality`,
    `RenderQuality.TerrainQuality` and `, terrain medium` in its summary. `High`: normal maps and height blending.
    `Medium`: the layers' normal maps are neither uploaded nor sampled (geometric normal, each layer's plain roughness; the
    roughness multiplier in the normal map's alpha is lost). `Low`: `Medium` with the splat weights mixed linearly.
    Implemented with feature bits (`ShaderFeatures.TerrainNormals`, set at `High` when a layer has a normal map, guards
    the sample of core slot 4, the three extension samples, the normal blend and the roughness multiplier;
    `TerrainHeight`, set above `Low`, guards the height blend) and with the material block (`MaterialBlock.Write` takes the
    quality: empty normal slots and normal scales of 0 below `High`, a height depth of 0 at `Low`), so reflection
    pipelines, which keep every bit, shade the same thing. `GpuResources` carries the quality (its pipeline keys, material
    blocks and texture list). No executor, packet or capture change; WGSL composed from parts as before.
    Viewer `terrainq=high|medium|low`, CLI `render demo:terrain --terrain medium`.
  - Phone, `main` (`a2c00cd`) against C31, hot steady state, GPU ms per frame and fps:

    | Variant | `main` | C31 |
    |---|---|---|
    | layered, `High` (all of C30) | 34 to 38 ms, 20 to 30 fps | 26.0 to 27.5 ms, 34 to 36 fps |
    | layered, `Medium` (the mobile default) | | 24.0 to 26.2 ms, 38 to 40 fps |
    | layered, `Low` | | 23.5 to 25.0 ms, 38 to 40 fps |
    | composed on the CPU | 22.9 to 23.5 ms, 42 fps | 22.4 to 23.7 ms, 41 to 43 fps |

    On the cold phone (first minute) `High` read 16.5 to 17.6 ms and 50 to 56 fps, against 21.4 to 22.5 ms and 40 to 44
    fps for `main`. The mobile default is now within about 1.5 ms of the composed ground, with a fifteenth of its texture
    memory.
  - Memory (`TerrainQualityTests`, the estimator, the demo's four chunks): 704 KiB at `High`, 363 KiB at `Medium` (four
    shared base colour maps and four splats), 5461 KiB composed.
  - Desktop: unchanged byte for byte. `sufficit-graphics render demo:terrain` at 640x440 and 1280x720, layered and composed,
    writes the same PNG with `a2c00cd` and C31 (`cmp`); GPU time unchanged there (opaque 2.0 to 2.5 ms at 1280x720 on the
    RDNA 2, where the unused lookups cost nothing measurable). `--terrain medium` differs from `High` by a mean of 0.26
    levels (0.02% of the pixels by more than 24) in that view: slightly flatter fine relief on the rock; `low` by 0.52 (0.66%):
    softer borders between layers. Visual regression 18 of 18 at a mean difference of 0.00; `PacketGoldenTests` unchanged.
  - Evidence: `TerrainQualityTests` (feature bits per level and for a terrain without normal maps, other materials
    untouched; the guards in the four scene module variants; slots, units, normal scales, height depth and the textures
    uploaded per level: 9, 5, 5; memory; the decision per device class and its overrides; reduced levels allocate 0 bytes per
    frame), `TerrainMaterialTests` (a terrain never has `ExtensionTextures`), `NativeTerrainQualityTests` on RADV (a terrain
    with tilted normal maps at `Medium` is byte for byte the same terrain without normal maps at `High`, and at `Low` the
    one without height blending either, while those parts change the image by 4.3 and 77 levels; the demo draws at
    `Medium` and `Low` with the 4-tap module without diagnostics). Unit tier 1167 passed in Debug and Release
    (`FrameAllocationTests`, `TestCategoryTests`, `SourceLayoutTests` included); Gpu tier 55 passed and 8 skipped (samples,
    Blender, RenderDoc) in Debug and Release on RADV.
  - Limitations: the quality is fixed for the renderer's lifetime. At `Medium` a layer that relied on its normal map's
    alpha for roughness variation is uniformly rough. Unused layers of a material still bind white textures and are
    sampled (four base colour samples whatever the layer count). The worker host takes the same options and modules but
    was not run on the phone.

## Delivery

- C27: `d18d6ae`, [CI #110](https://github.com/sufficit/sufficit-graphics/actions/runs/46642850842), `1.0.110`; sky generation in finer units and the C27/C30 records
  `a2c00cd`, [CI #114](https://github.com/sufficit/sufficit-graphics/actions/runs/46650869226), `1.0.114`.
- C30: `b47a313`, [CI #111](https://github.com/sufficit/sufficit-graphics/actions/runs/46643954119), `1.0.111`.
- C28 and C29: `394a308` and the record `f7cb8e5`, [CI #112](https://github.com/sufficit/sufficit-graphics/actions/runs/46647186113), `1.0.112` (macOS GPU job failed, not
  gating); `dfa457c` (culling timing asserted only with timestamp queries), [CI #113](https://github.com/sufficit/sufficit-graphics/actions/runs/46648771417), `1.0.113`.
- C31: `00c9a19`, [CI #115](https://github.com/sufficit/sufficit-graphics/actions/runs/46658762573), `1.0.115`.
