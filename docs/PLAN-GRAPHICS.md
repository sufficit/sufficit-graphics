# Plan: Sufficit.Graphics

Goal: a C# 3D graphics library, in the spirit of Babylon.js, where the scene,
assets, animation and physics live in .NET and the GPU backend is replaceable.
First consumer: [Ultima](https://github.com/sufficit/sufficit-game-ultima).

Scope since 2026-11-29: a Blazor PBR visualisation component, not a game engine. Ultima is the test bed, not the
scope; rain, water, wind and volumetric fog are frozen; the Babylon.js backend is frozen and will be retired. The
decision, the admission rule and the follow-up checkpoints (M1 to M14: real-GPU numbers, live scenes, picking,
synchronous frames, meshopt) are in [PLAN-MARKET-EVALUATION.md](PLAN-MARKET-EVALUATION.md). Checkpoints below that
only a game needs (the physics follow-ups; C12 is done) stay open as records and are not scheduled here.
Published as a separate MIT repository so it can be shared publicly.

## Packages

| Package | Scope |
|---|---|
| `Sufficit.Graphics` | Scene graph, transforms, meshes, PBR materials, textures, cameras, lights, skins, animation sampling, bounds. Pure C#, no GPU dependency. |
| `Sufficit.Graphics.Formats.Gltf` | glTF 2.0 / GLB reader and GLB writer, including common KHR extensions. |
| `Sufficit.Graphics.Formats.Gltf.Draco` | `KHR_draco_mesh_compression` decoder: pure C# port of the Draco decoder (Apache-2.0), plugged in through `GltfReadOptions.DracoDecoder`. |
| `Sufficit.Graphics.Formats.Blender` | FBX and USD to GLB through a local Blender in background mode (desktop and server). |
| `Sufficit.Graphics.Formats.Obj` | Wavefront OBJ + MTL reader. |
| `Sufficit.Graphics.Physics` | Segment mass model, centre of mass, damped pendulums, inverted-pendulum balance with event-driven profiles. |
| `Sufficit.Graphics.Babylon` | Blazor backend that mirrors a C# scene into Babylon.js (GPU skinning through linked bones). |

## Checkpoints

- [x] C1. Repository, solution, shared build props, MIT licence.
- [x] C2. Core scene model and animation sampling (step, linear, cubic spline).
- [x] C3. glTF 2.0 reader (JSON, GLB, data URIs, sparse accessors, quantization, skins, morph targets, animations, KHR_lights_punctual, KHR_texture_transform, KHR_materials_unlit, KHR_materials_emissive_strength) and GLB writer.
- [x] C4. OBJ + MTL reader.
- [x] C5. Physics package extracted and generalised from Ultima (`PlayerSegmentMass`, `PlayerBalance`, `PlayerLimbPendulums`).
- [x] C6. Babylon.js backend + Blazor viewer sample.
- [x] C7. Tests (unit + round trip) and validation against real-world assets (Quaternius, Khronos samples, Ultima).
- [x] C8. CI on GitHub-hosted runners (public repo), NuGet pack, viewer on GitHub Pages.
- [x] C9. Public repository created and pushed.
- [x] C10. Research of similar projects and improvement opportunities (`docs/RESEARCH-SIMILAR-PROJECTS.md`).
- [x] C11. NuGet publication through Trusted Publishing (policy `sufficit-graphics`, owner `sufficit`, workflow `ci.yml`, pattern `Sufficit.Graphics*`; repository variables `NUGET_USER`, `NUGET_PUBLISH=true`).
- [x] C12. Ultima consumes `Sufficit.Graphics.Physics` instead of its internal copies. Ultima `237a1be` references `1.*` (resolved 1.0.32): `PlayerSegmentMass`, `PlayerBalance` and `PlayerLimbPendulums` are adapters over `SegmentMassTable.DeLeva`, `CenterOfMass`, `BalanceController`, `SupportPolygon`, `DampedPendulum` and `FixedStepper`; the ankle swing keeps its foot model on `FixedStepper`. RulesSmoke replays golden values recorded from the old code (3 centre-of-mass poses, 9 balance runs including a fall on the same frame, 240 pendulum and 180 ankle frames); they match within 2.4e-7. The browser balance scenario passed on production in worker and main-thread modes. Library fix `57d7934` (1.0.30): the controller no longer accumulates time while fallen or not upright, and its clock uses the double step. Details: [Ultima activity](https://github.com/sufficit/sufficit-game-ultima/blob/main/docs/activities/202611291922-graphics-physics-package.md).
- [x] C13a. Own WebGPU renderer in the browser (`Sufficit.Graphics.WebGpu`): WGSL PBR, GPU skinning, alpha mask/blend with sorting, mipmaps, MSAA 4x, orbit camera in C#.
- [x] C13b. WebGPU lights, shadows and morph targets: up to 8 glTF punctual lights, a directional shadow map (2048, PCF 3x3, light projection fitted in C#), GPU morph targets, Khronos PBR Neutral tone mapping. The viewer defaults to WebGPU and falls back to Babylon.js.
- [x] C13d. WebGPU renderer completion: image-based lighting, KTX2, point/spot shadows, second UV set, alpha-masked shadow casters.
  Closed 2026-11-30: IBL in C15a, KTX2 in M10 (browser) and C13c7 (native), point and spot shadows in C15g and C15k,
  the second UV set in C15e, alpha-masked casters in C15f.
- [x] C13c. Desktop backend (Vulkan/Metal/D3D12) over the same frame packet (`Sufficit.Graphics.WebGpu.Native`).
  Follow-up: drop the WebGPUSharp workarounds once a release fixes EmilSV/WebGPUSharp#2 and #3.
  - [x] C13c1. Binding decision: WebGPUSharp 0.5.8 over Dawn (see Decisions and the C13c evidence).
  - [x] C13c2. Native executor: a C# port of the JS executor, function by function, replaying the same packet with the
    same WGSL. Every pass is ported: cascaded, spot and point-light shadows with masked casters, the planar mirror,
    water, the opaque copy for transmission, rain, the 6-level bloom, and the output pass (tone mapping, SSAO, fog and
    volumetrics). It also ports the IBL projection and GGX prefilter, mipmaps and alpha-to-coverage. Shared C#
    instead of copies: `EnvironmentUpload` (IBL preparation) and `WebGpuRenderer.DrawnScene` (scene plus ground).
  - [x] C13c3. `NativeRenderer` (offscreen, synchronous) and `sufficit-graphics render`: glTF or a viewer demo
    (`demo:forest|night|lake`) to PNG, with the viewer's camera and lighting options and `--compare`.
  - [x] C13c4. Parity with the browser on the visual-regression scenarios and tests that run without a GPU.
  - [x] C13c5. Windowed presentation: `NativeRenderer.CreateForWindow(NativeWindowHandle)` and `Present(w, h, dt)`
    (Dawn surface, BGRA8 or RGBA8, Fifo or mailbox), and `samples/Sufficit.Graphics.Desktop` (SDL3: orbit, zoom,
    animation playback, resize). Evidence under C13c5 below.
  - [x] C13c6. Validate on Windows (Direct3D 12) and macOS (Metal): a CI matrix renders every native test on WARP and
    on the macOS runner's Metal device, with the parity test (evidence under C13c6 below).
  - [x] C13c7. Native texture decoding beyond PNG, JPEG, BMP and TGA: WebP through a managed decoder
    (Sdcb.SimdCodecs.Webp, MIT) and KTX2 through the upstream Basis transcoder in the new package
    `Sufficit.Graphics.WebGpu.Native.Ktx2` (`NativeRendererOptions.UseKtx2()`). See the C13c7 evidence.
  - [x] C13c8. Report upstream that WebGPUSharp 0.5.8 never delivers Dawn's uncaptured-error callback (error scopes
    work). Filed on 2026-11-30 after re-verifying against 0.5.8 and `main` 92efeb0:
    [EmilSV/WebGPUSharp#2](https://github.com/EmilSV/WebGPUSharp/issues/2) (uncaptured-error and device-lost callbacks
    never invoked: the trampolines cast the user delegates to types with a leading `DeviceHandle`, and an empty `catch`
    hides the `InvalidCastException`) and [#3](https://github.com/EmilSV/WebGPUSharp/issues/3) (typed mapped-range
    helpers take `offset` in bytes but `size` in elements, while the inherited docs say bytes). Move to a released fix
    when one exists; the original draft is in [upstream/webgpusharp-uncaptured-error.md](upstream/webgpusharp-uncaptured-error.md).
  - [x] C13c9. Give the viewer canvas an integer CSS height (it was 441 pixels in 440.81 CSS pixels), so browser
    captures stop resampling. Then regenerate the goldens and compare native against them directly. Evidence under
    C13c9 below.
- [x] C14. FBX and USD import through offline conversion to glTF (2026-11-29).
  - Decision: `Sufficit.Graphics.Formats.Blender` runs Blender (4.2 or later) in background mode with an embedded
    script (`convert.py`: empty factory scene, `import_scene.fbx` or `wm.usd_import`, `export_scene.gltf` as GLB),
    then `GltfReader` reads the GLB. The CLI `convert` and `inspect` commands use it for `.fbx`, `.usd`, `.usda`, `.usdc`
    and `.usdz`. The core and the glTF packages stay free of native code.
  - Alternatives evaluated:
    - Assimp (BSD-3; AssimpNet is MIT) is native code per platform, so it does not reach WebAssembly either. Its FBX
      importer is weaker on skins and animation, and its USD support (through tinyusdz) is experimental.
    - The Autodesk FBX SDK is proprietary. FBX2glTF (BSD, archived) needs that SDK, and Apple's `usdzconvert` needs
      Python USD.
    - Blender is GPL, but it runs as a separate program, so the licence of the library is unaffected. It has the best
      free FBX and USD importers and the reference glTF exporter.
    - A managed FBX or USD parser would be a project of its own: binary FBX, USD crate files and composition.
  - Blender is found through `SUFFICIT_BLENDER`, then `blender` on the `PATH`, then the default macOS and Windows
    install folders. Without it, the error says where to get it and how to point to it. `inspect` reports the files as
    `SKIP` instead of failing.
  - USD transform time samples arrive in Blender as Transform Cache constraints, not actions. The script detects them
    and exports with `export_animation_mode="SCENE"`, which bakes the timeline.
- [x] C15a. R1 + R2: image-based lighting and HDR pipeline.
  - `EnvironmentMap`: Radiance `.hdr` decoder, SH9 diffuse irradiance and the procedural neutral studio, all in C#.
  - GPU projection and GGX prefilter with C# WGSL; BRDF LUT computed in C#; Fdez-Agüera multiple scattering.
  - `rgba16float` scene target and output pass (PBR Neutral, AgX, ACES, exact sRGB); optional skybox; fidelity preset.
- [x] C15b. R6, first part: frustum culling in C# (camera and shadow frusta), automatic instancing of equal opaque draws and shadow casters, cached local bounds, flattened world update, Arvo AABB transform in the core.
- [x] C15c. R6, rest: delta packets and WASM AOT.
  - Delta packets: persistent object slots, only changed slots re-sent as runs, and every pass draws through one
    instance-index list, so shadow and mirror passes no longer duplicate objects. The executor asks for a full
    resend after a dropped packet or a new buffer.
  - The published viewer is compiled ahead of time with WASM AOT, opt-in with `-p:ViewerAot=true` (the Pages
    workflow passes it). `global.json` pins the .NET 10 SDK: GitHub runners now ship SDK 11, which asked for the
    `wasm-tools-net10` workload and failed CI.
  - Render bundles and GPU culling are deferred on measurements: the JS executor takes 0.1 ms per frame, so the
    bottleneck is no longer there.
- [x] C16. Nature and light effects (requested 2026-11-28; every sub-item done, frozen since the 2026-11-29 scope
  decision: kept, not evolved):
  - [x] C16a. Wind: `Weather.Wind` in the core (one formula for renderer and physics), GPU vegetation sway per material `WindResponse`, aerodynamic drag in the physics package.
  - [x] C16b. Water and mirror: `WaterSurface` component; Gerstner waves on the GPU, planar reflection pass (mirrored camera, clip plane), refraction with depth absorption, Fresnel and foam.
  - [x] C16c. Rain: procedural GPU streaks around the camera, wet surfaces (darker, smoother upward faces), ripples on water.
  - [x] C16d. Focal and non-focal lights: spot-light shadows, volumetric in-scattering (light cones and point-light halos) with height fog.
- [x] C17. `KHR_draco_mesh_compression` decoding in pure C# (2026-11-29).
  - `Sufficit.Graphics.Formats.Gltf.Draco` is a port of the google/draco decoder (revision d6c1acf, Apache-2.0; the
    package is Apache-2.0 with a `NOTICE`). It covers mesh bitstream 2.2, which is what Draco 1.1 and later encoders
    write and what every Khronos sample uses:
    - Connectivity: sequential (compressed and raw indices) and edgebreaker with standard and valence traversals,
      topology splits, and attribute seams.
    - Attribute decoders: generic, integer, quantization and octahedral normals, with depth-first and
      prediction-degree traversals.
    - Predictions: delta, parallelogram, constrained multi-parallelogram, portable texture coordinates and geometric
      normals, with the wrap and canonicalized octahedron transforms.
    - Entropy coding: rANS symbols (tagged and raw) and rANS bits.
  - The glTF package defines `IDracoMeshDecoder` and `GltfReadOptions.DracoDecoder`. `options.UseDraco()` plugs in the
    decoder. The reader feeds the decoded data to the primitive's accessors and normalises integer attributes when the
    accessor says so. Without a decoder, it fails with a message that names the package. The viewer and the CLI use it.
  - Not supported, each with a `DracoException`:
    - Point clouds (kd-tree and sequential).
    - Bitstreams older than 2.2.
    - The deprecated predictive edgebreaker, multi-parallelogram and old texture coordinate predictions.
    - Draco metadata, which is skipped.
- [x] C15d. R3: KHR material extensions (factors): `ior`, `specular`, `clearcoat`, `sheen`, `transmission` and `volume` in the core material, glTF reader/writer and the WebGPU shader (clear coat GGX lobe, Charlie sheen, refraction of a copy of the opaque scene with Beer attenuation).
- [x] C15e. R3 follow-ups (material coverage, 2026-11-29): per-slot `texCoord` and KHR_texture_transform for every
  texture slot, TEXCOORD_1 and TANGENT streams; the extension textures (transmission, thickness, specular and specular
  colour, clear coat with roughness and normal, sheen colour and roughness) through five shared texture units;
  KHR_materials_pbrSpecularGlossiness converted to metallic-roughness with KHR_materials_specular; iridescence,
  anisotropy and dispersion; a mip chain of the opaque-scene copy for rough transmission; the SpecularTest dielectric
  brightness (the IBL Fresnel rise now scales with F90). Transmissive shadows moved to C15l.
- [x] C15l. Transmissive shadows (2026-11-29): transmissive casters (KHR_materials_transmission, with volume
  attenuation) cast coloured, partial shadows from the cascades, spot lights and point lights.
  - They stay out of the depth passes. After them, each shadow pass that a transmissive caster reaches draws it into a
    tint layer (`rgba8unorm`, `SceneLighting.TransmissiveShadowMapSize`, default 512, cleared to white, multiplicative
    blend). The fragment keeps base colour times transmission times Beer attenuation over the thickness, less the Fresnel
    loss per interface; a closed surface carries the square root per face (two faces per wall), a double-sided sheet
    carries all of it. It only counts where the caster is in front of the opaque depth map of the same pass (a
    comparison sample, so the receiver lit by the depth map is the surface behind it).
  - The scene shader already uses the 16 sampled textures WebGPU guarantees, so the layers reach it through a storage
    buffer: the executor copies them after the tint passes, behind a 64-word table (shadow pass slot to layer, the size
    in the last word). Receivers multiply the depth visibility by four bilinear taps of the layer; transmissive surfaces
    and the fog and water passes keep the plain depth shadow.
  - C# decides which passes get layers, the slots, the batching and the per-pass map to test against. The packet header
    grows from 34 to 38 words (33 tint layers, 34 layer size, 35 tint draws, 36 pass entry size, 37 table size); the tint
    section comes last and only when a pass has a layer. `SceneLighting.TransmissiveShadows = false` restores the old
    behaviour (no shadow). Both executors replay it; viewer `demo=glass` and `tshadows=0`, CLI `demo:glass`,
    `--tshadows 0`.
- [x] C15f. R5: cascaded shadow maps.
  - Directional lights get up to 4 cascades (default 3, 80 m) with the practical split, bounding-sphere
    orthographic projections snapped to texels, per-cascade caster culling and globals, and a 16-bit depth array.
  - Spot lights use one perspective layer.
  - Alpha-masked casters cut their silhouette in a second shadow pipeline.
- [x] C15g. R5 follow-ups.
  - Reverse-Z: `OrbitCamera.ReversedProjection` (near at depth 1, far at 0, same clip volume, so C# frustum culling is
    unchanged). The main depth is `depth32float`, cleared to 0 and tested with `greater`. C# sends format, compare and
    clear to the executor at creation, and they are used by the main, water, rain and mirror pipelines. Fixed every
    scene-depth consumer: SSAO and fog treat depth 0 as sky, the water's thickness test, and the skybox ray built from
    the far plane (z = 0). Shadow maps keep conventional 16-bit depth.
  - Cascade blending: `SceneLighting.ShadowCascadeBlend` (default 0.15 of each cascade's depth range) goes to
    `cascadeInfo.z`. `shadow()` cross-fades into the next cascade inside the band, and the last cascade fades out
    before `ShadowDistance`.
  - Point-light shadows: `SceneLighting.PointShadows` (default 2, at most 4) picks the point lights whose reach is on
    screen, strongest first (intensity over squared camera distance). C# builds six face projections, slightly wider than
    90° so the 3x3 PCF stays inside a face. The faces are culled per face, and the light's own fixture (its node and parent)
    does not cast. A second `depth16unorm` array (`PointShadowMapSize`, default 512) holds them. The shader picks the face by
    the major axis. Lights carry their cube slot in `cone.y`, and the fog's in-scattering uses the same visibility.
  - Packet: per-cascade globals copies were replaced by one 16-word matrix per shadow pass, read at a dynamic offset
    (group 2). Header grew to 28 words: 23 point-face passes, 24 face size, 25 point layer capacity, 26 cascade layer
    capacity. The executor sizes both shadow arrays from the header. Globals grew to 740 words.
- [x] C15h. R4: image quality.
  - Geometric specular anti-aliasing (Tokuyoshi and Kaplanyan) from the screen-space normal variance.
  - Alpha-to-coverage for masked materials under MSAA: a pipeline override constant set by the executor, and a
    sharpened alpha.
  - Screen-space ambient occlusion in the output pass (12 samples, depth-reconstructed position and normal, same-surface
    neighbours).
  - Bloom: a 6-mip dual-filter chain with a soft threshold and Karis averaging; intensity, threshold and scatter come
    from C#.
  - FXAA was not added: MSAA 4x plus specular anti-aliasing cover it.
- [x] C15i. R7 (first part): visual regression in CI.
  - `tests/visual/run.mjs` serves the published viewer, renders five fixed scenarios in headless Chrome with
    SwiftShader WebGPU (forest, night with fog, DamagedHelmet and ClearCoatCarPaint in the fidelity preset, the
    AlphaBlendModeTest cutouts) and compares each canvas with `tests/visual/goldens/*.png`.
  - Tolerance: mean channel difference at most 2.5 and at most 2% of pixels off by more than 24 levels; any page error
    fails. Two local runs gave a difference of 0.00 on every scenario.
  - The Pages workflow runs it after publishing and before deploying, so a regression blocks the deploy. Captures,
    diffs and the summary are uploaded as the `visual-regression` artifact. Khronos models are downloaded in the job.
  - Update goldens with `node tests/visual/run.mjs <wwwroot> --update` after an intended visual change.
  - Still open: registering as a renderer in the Khronos Render Fidelity generator.
- [x] C15j. R7 (second part): the full Render Fidelity suite, run locally (2026-11-29).
  - `tools/fidelity/render.mjs` implements the generator's command-renderer protocol: it serves the viewer and the
    scenario files, captures over black and over white to recover a transparent background, and waits for the model
    and "IBL ready". `render-all.mjs` runs the 85 scenarios 8 at a time (about 10 minutes); `score.mjs` reproduces
    the generator's metric.
  - Result: -16.85 dB mean against Blender Cycles (-17.05 dB with the ACES preset, 6bd9db6), versus Babylon.js -17.50, model-viewer -17.55, glTF Sample
    Viewer -17.60 and Filament -18.24 (lower is closer). Full table in [FIDELITY-RESULTS.md](FIDELITY-RESULTS.md).
  - Bugs found and fixed:
    - An environment assigned after `LoadAsync` (an HDR still downloading, or a runtime switch) never reached the
      GPU. The frame loop now uploads it, and `WebGpuRenderer.EnvironmentReady` reports when it is in use.
    - The Radiance decoder added half a step to the mantissa, so gegl's black pixels (zero mantissa, non-zero
      exponent) became light: `spot1Lux.hdr` decoded with a mean of 37 instead of 0.05.
    - The fidelity preset kept bloom and SSAO; the references have neither.
    - A zero orbit radius produced no image; animated models were captured mid-clip (`still=1` keeps the rest pose,
      like every reference).
  - Mean before the fixes: -15.00 dB.
  - Submitted on 2026-11-29 as [KhronosGroup/glTF-Render-Fidelity-Generator#6](https://github.com/KhronosGroup/glTF-Render-Fidelity-Generator/pull/6)
    from the `sufficit/glTF-Render-Fidelity-Generator` fork (goldens in Git LFS). After acceptance: the `engines.json`
    entry in the website repository.
- [x] C15k. Lights and shadows (2026-11-29).
  - Spot shadows within a budget: `SceneLighting.SpotShadows` (default 4, at most 8) picks the spot lights whose cone
    reaches the screen, strongest first (intensity over squared camera distance), like the point budget. One layer each
    in a spot array (`SpotShadowMapSize`, default 1024); cascades are only for the directional light (or default sun).
  - Local shadow quality: spot and point maps are `depth32float` (cascades stay 16-bit; C# sends both formats at
    creation). 16-tap Poisson PCF of bilinear comparisons (1.5 texels); biases in texels at the receiver: a normal
    offset that grows towards grazing angles and a depth bias along the light ray of 1 texel plus 1 per unit of slope
    (at most 4). Point faces keep 3 texels per side beyond 90° for the filter. Fog takes one tap per step.
  - Clustered forward lighting: the globals keep up to 8 directional lights; point and spot lights (up to 4,096) go to
    a storage buffer and `LightClusters` lists them in 16x9x24 clusters (tiles in NDC, exponential depth slices up to
    the farthest light), built in C# from each light's bounding sphere (the cone's for spots). The surface shader, the
    fog march and the mirror pass (which loops over every local light) read the same data.
  - Packet: header 34 words (27 spot passes, 28 spot map size, 29 spot layer capacity, 30 local lights sent, 31 light
    size, 32 cluster words sent, 33 reserved). The light and cluster sections come last and are sent only when they
    change (0 keeps the executor's copy; `full` resends). Globals 884 words from `GlobalsLayout`.
  - Viewer: `demo=lights&count=` (a plaza of coloured point lights over columns and four spots; lamps drift unless
    `still=1`). New visual scenario `many-lights` (68 lights, fog). `gpu-bench.mjs` has two many-lights scenarios.
- [ ] C15. Renderer roadmap from [RESEARCH-RENDERER-COMPARISON.md](RESEARCH-RENDERER-COMPARISON.md): R1 image-based lighting with a neutral default environment, R2 HDR target and output pass, R6 instancing and culling, R3 KHR material extensions, R5 cascaded shadows, R4 specular anti-aliasing and post effects, R7 fidelity goldens in CI.
  Status 2026-11-30: R1 to R6 done; R7 done except the listing, which waits for the Khronos review of
  [glTF-Render-Fidelity-Generator#6](https://github.com/KhronosGroup/glTF-Render-Fidelity-Generator/pull/6) and then the
  website's `engines.json`.
- [x] C18. Telemetry and debugging (opened 2026-11-30; first phase, T1, T4, T5 and the first part of T6, done
  2026-11-30; second phase, T3, T6, the T5 budget, T2, T12, T8 and T7, done 2026-11-30; third phase, the leftovers
  (gauges, device texture limit), T13, T9, T10 and T11, done 2026-11-30, which closes the checkpoint). Comparison and designs:
  [RESEARCH-RENDERER-COMPARISON.md, "Improvement opportunities"](RESEARCH-RENDERER-COMPARISON.md#improvement-opportunities)
  (T1 to T13). Passes as data, fidelity registration and the `FrameBuilder` split stay under M4, M9 and M13 in
  [PLAN-MARKET-EVALUATION.md](PLAN-MARKET-EVALUATION.md).
  - [x] T1. Structured diagnostics: `WebGpuDiagnostic` (code, severity, source) through `WebGpuRenderer.Diagnostic` and
    `<WebGpuView OnDiagnostic>`, fed by WGSL compilation info, uncaptured errors, device loss, texture and frame
    failures; native `Messages` mapped to the same codes.
    - Delivered: `WebGpuDiagnostic` (code, severity, source, message, detail, resource id, count) with the stable enum
      `WebGpuDiagnosticCode` (`Other` 0, `ShaderCompilation` 1, `Validation` 2, `OutOfMemory` 3, `Internal` 4,
      `DeviceLost` 5, `TextureDecodeFailed` 6, `Ktx2Unavailable` 7, `FrameFailed` 8, `EnvironmentFailed` 9,
      `SyncFramesUnavailable` 10). The JS executor reports raw facts through one `OnDiagnostic` callback (compilation
      info of all nine modules, `uncapturederror`, `device.lost` except after dispose, the texture and frame catches,
      failed synchronous exports), forwarding repeats at powers of two; C# words them (`BrowserDiagnosticFacts`) and a
      shared `DiagnosticLog` raises each distinct report once and keeps the last 64 with counts. Environment failures
      are reported from C# and the previous lighting stays. Natively, `NativeRenderer.Diagnostic`/`Diagnostics` come
      from compilation messages, error scopes, device loss and the executor (`NativeDiagnosticFacts`);
      `Messages` is their text, unchanged. `<WebGpuView OnDiagnostic>` replays reports raised before it was ready.
    - Evidence: `WebGpuDiagnosticTests` (every executor kind, repeat counting, the bound, the code values) and the GPU
      tests `NativeDiagnosticsTests` (a corrupt PNG gives one `TextureDecodeFailed` with its id on RADV; a 131072-texel
      cascade map gives `Validation: Texture size ... exceeded maximum texture size`). In headless Chrome, facts
      injected through `window.__sufficitGraphicsWebGpu.report` reached C# once each, and the viewer printed them.
  - [x] T4. `SceneLighting.DebugView`: material channels, normals, tangents, UVs, direct or IBL only, shadow cascades,
    light-cluster heat map; one globals word, shared WGSL, channel names as in the glTF Sample Renderer.
    - Delivered: `DebugView` (`BaseColor`, `Alpha`, `Metallic`, `Roughness`, `Occlusion`, `Emissive`, `ShadingNormal`,
      `GeometryNormal`, `Tangent`, `Bitangent`, `Uv0`, `Uv1`, `DirectOnly`, `IblOnly`, `ShadowCascades`,
      `LightClusters`) in a new `debug` globals field (view, raw-output flag decided in C#). The scene shader branches on
      the uniform after material evaluation; the output pass copies value views without tone mapping, fog, SSAO or
      bloom. No executor change. Viewer option `debug=`. Water and rain keep their own shading (frozen features).
    - Evidence: `DebugViewTests` (globals word and mode per view, a branch for every value), `GlobalsLayoutTests` (888
      words), and on RADV `NativeDebugViewTests`: all 17 views replay `TestScenes.Everything()` with no diagnostic, and
      the box's base colour reads (231, 89, 89) (sRGB of 0.8, 0.1, 0.1), roughness 128, metallic and occlusion 255.
      SwiftShader captures of every view looked right: DamagedHelmet channels and normals, forest cascades red, green
      and blue by distance with shadows darkened, the glass demo split into sun-only and IBL-only light, and the 68-lamp
      scene as a heat map that turns red where lamps crowd. Two visual scenarios were added (`debug-shading-normal`,
      `debug-shadow-cascades`); the earlier eight stayed at 0.00 mean difference. Native/browser parity on
      DamagedHelmet: mean 0.25, 0.15% off (RADV).
  - [x] T5. GPU memory accounting in bytes per category, computed in C# from what `GpuResources` and `SceneLighting`
    already know, in `WebGpuStats`.
    - Delivered: `GpuMemory` (textures, meshes, buffers, render targets, shadow maps, environment, total) in
      `WebGpuStats.Memory`, `WebGpuRenderer.Memory` and `NativeRenderer.Memory`, from `GpuMemoryEstimator`: texture
      sizes read from PNG, JPEG, WebP, BMP and KTX2 headers (RGBA8 with mips; Basis KTX2 as 16-byte blocks), 104 bytes
      per vertex plus 32-bit indices, and the executors' own target, shadow-array and tint-layer rules. Cached per id;
      no JavaScript. Released ids are left out (the native executor keeps their objects until the next load).
    - Evidence: `GpuMemoryTests` (headers, mip chains, KTX2 blocks, every category of a textured box, releases) and the
      GPU test `NativeMemoryTests`. DamagedHelmet at 640×440 reads 191.7 MiB: textures 106.7 (five 2048² maps),
      meshes 1.6, targets 19.4, shadows 60.0 (allocated even with shadows off), environment 4.0.
    - Completed (2026-11-30): `WebGpuViewOptions.MemoryBudget` and `NativeRendererOptions.MemoryBudget` (bytes, null or 0
      off) raise `WebGpuDiagnosticCode.MemoryBudgetExceeded` (11, warning, with the per-category estimate in the message)
      once per upward crossing (`GpuMemoryBudget`; it re-arms after the estimate drops below). Checked after a load and
      after uploads, on size changes, on the first frame after a load (shadow arrays) and, in the browser, on
      `StatsAsync`; never per frame. Nothing is evicted. Viewer option `budget=<MiB>`.
    - Evidence: `GpuMemoryBudgetTests` (crossing, re-arming, disabled), `WebGpuDiagnosticTests` (code 11), the GPU test
      `NativeMemoryBudgetTests` (a 1 MiB budget gives one report over four frames and a resize; a 1 TiB budget none), and
      in headless Chrome `model=DamagedHelmet.glb&budget=100` printed `Warning MemoryBudgetExceeded: Estimated GPU memory
      145.8 MiB exceeds the budget of 100.0 MiB` (textures 106.7, targets 33.5, environment 4.0) once.
  - [x] T3. GPU timestamp queries per pass (`timestamp-query`, header flag, C#-owned pass table, a non-blocking ring of
    readback buffers) exposed as `WebGpuStats.GpuMs` and `Passes`, mirrored natively and printed by `gpu-bench.mjs`.
    - Delivered (2026-11-30): `WebGpuViewOptions.GpuTiming` and `NativeRendererOptions.GpuTiming` (off by default; the
      viewer turns it on, `gputiming=0` turns it off) ask for `timestamp-query` only when the adapter has it. Header word
      38 (header 39 words) asks for timing per frame. C# owns the pass table: `RenderPassKind` (cascade, spot and point
      shadow, transmissive shadow, reflection, opaque, scene copy, transparent, bloom, output; stable values) sent by name
      as `options.passKinds`. Both executors begin every frame render pass through one `beginPass`/`BeginPass` that adds
      `timestampWrites` (256 queries, 128 passes), resolve into the free buffer of a ring of three, map it without
      waiting, and keep raw (kind, nanoseconds) pairs; `GpuTimings.Aggregate` sums them by kind. `WebGpuStats.GpuMs` (sum
      of the timed passes, null without the feature or before the first result) and `Passes` (`PassTiming`: kind, count,
      ms), `NativeRenderer.GpuMs`, `Passes` and `GpuTimingSupported`. Natively the maps complete on WebGPUSharp's event
      thread (its map callback's span is the status message, not the data, and the mapped range is counted in elements).
      The viewer status line adds `GPU n ms (pass ms, ...)`; `gpu-bench.mjs` prints `GPU ms` and `GPU per pass` columns
      (`--precise` adds `--enable-webgpu-developer-features`, without which Chrome rounds to 100 µs).
    - Evidence: `GpuTimingTests` (header word, sums by kind, unknown kinds, null when nothing was measured, the pass
      table names every kind) and the GPU test `NativeTimingTests` on RADV: `TestScenes.Everything()` timed every kind
      except the scene copy (the native executor has no copy mips): cascade 0.07 ms ×3, spot 0.07, point 0.13 ×6,
      transmissive 0.07 ×4, reflection 0.07, opaque 0.13, bloom 0.07 ×11, output 0.07; Dawn quantises timestamps to
      2^16 ns by default, so tiny passes read 0.07 ms. In headless Chrome SwiftShader has the feature too (lake: 529 ms,
      opaque 367). Real GPU (`gpu-bench.mjs --gpu real --precise`, AMD RDNA 2 integrated, 1280×720, machine load around
      15 from another session, so read the numbers relatively), GPU ms per frame and the largest passes: forest 11.9
      (opaque 7.1, output 3.6), lake 8.5 (opaque 3.3, output 3.4), night 17.7 (output 13.6: the volumetric fog, which
      answers the 2026-11-29 ablation in one run), 104 lights 16.8 (opaque 12.2), 260 lights 28.5 (opaque 23.9),
      live 7.6, DamagedHelmet 8.3 (opaque 3.5, output 3.5); bloom is 0.37 ms for its 11 passes everywhere.
  - [x] T6. `<WebGpuDiagnostics>` overlay component (stats, per-pass GPU time, memory, diagnostics, debug-view and cost
    toggles) replacing the viewer's status line.
    - First part done (2026-11-30): `<WebGpuDiagnostics Renderer="r" />`, an opt-in Blazor component without
      JavaScript that polls `StatsAsync` at `Interval` (1 s). Collapsed: fps, draws, C#/JS ms, KiB/frame, MiB and the
      error count; expanded: adapter, instances, updated objects, resources, memory per category, the last diagnostics
      (coloured by severity) and a debug-view picker. The viewer shows it with `stats=1` (`stats=open` starts
      expanded) next to the status line, which keeps the tokens the scripts wait for (`fps`, `N draws`, `IBL ready`)
      and now also the latest diagnostic, before `picked`. Checked in headless Chrome: the expanded panel over
      DamagedHelmet listed the memory above and two injected diagnostics, and choosing `ShadingNormal` in the picker
      switched the canvas to the normal view.
    - Completed (2026-11-30): the collapsed line adds `GPU n ms`; expanded, a GPU row lists the time per pass kind
      (`PassTiming`, with counts) when `GpuTiming` is on and the adapter has timestamp queries; cost toggles switch
      `Lighting.Shadows`, SSAO (`AmbientOcclusion`), `Bloom` and the scene's fog (`Weather.FogDensity`), and a toggle
      turned off remembers the value it replaced. The viewer's status line stays next to the overlay instead of being
      replaced (decision of this phase): scripts, `gpu-bench.mjs` and the visual tests read its tokens (`fps`, `N draws`,
      `IBL ready`, `GPU n ms (...)`, `picked`).
    - Evidence: headless Chrome on the AMD RDNA 2 adapter, `demo=night&stats=open`: the panel listed spot shadow ×2,
      point shadow ×6, opaque, bloom ×11 and output; unticking the four toggles took the frame from 41 draws and
      10.96 ms of GPU time (output 7.94 ms) to 11 draws and 2.75 ms (opaque 2.49, output 0.27), shadow memory to 0, and
      ticking them again restored 41 draws and 10.62 ms (output 7.92).
  - Validation of the first phase (2026-11-30, RADV on the maintainer's desktop and SwiftShader in headless Chrome): unit
    tier 616 passed in Debug and Release (`FrameAllocationTests` included); GPU tier 28 passed in Debug and Release (5
    sample tests skipped there); samples tier 39 passed (8 Blender tests skipped); visual regression 10 of 10 at 0.00
    mean difference, the two new goldens reproduced on a second run.
  - [x] T2. Device-lost recovery: recreate the device, re-upload from `GpuResources`, send a full packet, bounded retries.
    - Delivered (2026-11-30): C# decides. Browser: the executor reports `device-lost` (any reason except its own
      dispose); `WebGpuRenderer` waits (`DeviceRecovery.Delay`: 0.25 s doubled, at most 4 s), reports
      `DeviceRecovering` (12, info, loss and attempt numbers), calls the new `recover()` of the JS API (abandons the old
      executor, aborts its pointer listeners, creates a new adapter, device and executor on the same canvas and keeps the
      synchronous exports), resets the upload cursors and the uploaded environment so the next frame uploads everything
      from `GpuResources`, and reports `DeviceRestored` (13). A new executor asks for a full packet on its first frame (both
      executors). After `WebGpuViewOptions.DeviceRecoveryAttempts` (3; 0 disables) failures it reports
      `DeviceRecoveryFailed` (14, error) and raises `RecoveryFailed`, and `<WebGpuView>` shows its unavailable panel.
      Native: `NativeRenderer` recreates adapter, device and executor before the next `Load`, `Render` or `Present`
      (surface configured again), uploads everything and reports the same codes; `DeviceRecoveryAttempts`, `DeviceLost`.
      WebGPUSharp 0.5.8 completes the device's lost future but never calls `DeviceDescriptor.DeviceLostCallback`, so the
      renderer polls that future without waiting (`WaitAny` with timeout 0) once per frame; the native loss reason is
      therefore reported as `Unknown`.
    - Evidence: `DeviceRecoveryTests` (back-off, wording, codes), `WebGpuDiagnosticTests` (codes 12 to 14), the GPU test
      `NativeDeviceRecoveryTests` on RADV (destroying the device gives `DeviceLost`, `DeviceRecovering`, `DeviceRestored`,
      the next image equals the one before at mean difference 0.00, and timestamps keep working), and headless Chrome
      (SwiftShader): `window.__sufficitGraphicsWebGpu.loseDevice()` on DamagedHelmet logged `DeviceLost (destroyed)`,
      `DeviceRecovering (loss 1, attempt 1 of 3)` and `DeviceRestored`, and the screenshot afterwards showed the helmet
      with its textures, IBL and shadow. Not exercised: the failure path in a browser (every attempt failing) and a real
      driver reset.
  - [x] T7. `Meter` and `ActivitySource` named `Sufficit.Graphics` (frame build, GPU time, uploads, loads, decoders,
    native renders), allocation-free on steady frames.
    - Delivered (2026-11-30): `GraphicsTelemetry.Name` (`Sufficit.Graphics`, core); each package creates its own meter
      and source under that name (`WebGpuTelemetry`, `GltfTelemetry`). Instruments: histograms `graphics.frame.build`
      (C# ms, both renderers, through `WebGpuTelemetry.Build` at the three call sites) and `graphics.frame.gpu` (ms; native
      per frame with timestamp queries, browser on each `StatsAsync`), counters `graphics.packet.bytes`,
      `graphics.uploads.bytes` (encoded textures, vertex streams and indices) and `graphics.diagnostics` (tag `code`,
      repeats included). Activities: `graphics.load`, `graphics.upload` (only when something is pending),
      `graphics.environment.prepare`, `graphics.render` (native), `graphics.ktx2.transcode`, `graphics.gltf.read`,
      `graphics.draco.decode`, `graphics.meshopt.decode`. Per-frame instruments have no tags and record only when
      enabled. Observable gauges were completed afterwards (see the leftovers below).
    - Evidence: `GraphicsTelemetryTests` (with a `MeterListener` attached, 500-tree frames allocate 336 bytes each with
      and without telemetry, the builder's existing baseline, so the instruments add 0 in Debug and Release; diagnostics
      counted by code with repeats; glTF read and environment preparation traced) and the GPU test
      `NativeTelemetryTests` on RADV (load, upload, environment and four render activities; `graphics.frame.gpu`
      recorded 0.66 to 0.98 ms).
  - [x] T8. GPU object labels and per-pass debug groups; `NativeRenderer.CaptureNextFrame` through the RenderDoc API.
    - Delivered (2026-11-30): `WebGpuViewOptions.Labels` and `NativeRendererOptions.Labels` (off by default). C# words the
      labels (`GpuLabels`: `texture 3 <name>`, `material 1 <name>`, `mesh 0 (24 vertices)`, `pipeline 2 (blend, triangle-list,
      mask)`) and sends them as a trailing argument of each create call; both executors set them on the GPU objects.
      Passes get their kind's label (`GpuTimings.PassLabels`) and one debug group per run of passes of the same kind,
      opened in `beginPass`/`BeginPass` and closed before the frame's encoder finishes. Native capture:
      `RenderDocApi` (the in-application API 1.1.2: path template, start and end frame capture, last capture path) is
      found when RenderDoc is already in the process (`dlopen` with `RTLD_NOLOAD`, `GetModuleHandle`) or loaded before the
      WebGPU instance from `NativeRendererOptions.RenderDocLibrary`; `NativeRenderer.CaptureNextFrame(prefix, out reason)`,
      `RenderDocAvailable`, `LastCapture`. Without RenderDoc it answers false with the reason and nothing changes. The CLI
      gains `render ... --timing --capture <prefix> [--renderdoc <lib>]`.
    - Evidence: the GPU test `NativeLabelTests` (labels and groups change neither the image nor the diagnostics; without
      RenderDoc a capture is refused with a reason; with `SUFFICIT_GRAPHICS_RENDERDOC` set it writes a capture). With the
      RenderDoc 1.41 release archive (not installed; its Vulkan layer registered through `VK_ADD_IMPLICIT_LAYER_PATH` with
      the library path patched) the test wrote a 1.5 MB `.rdc` of `TestScenes.Everything()` on RADV, and
      `renderdoccmd convert` to XML showed one debug group for each pass kind (cascade, spot, point and transmissive
      shadow, reflection, opaque, transparent, bloom, output). `sufficit-graphics render demo:night --timing --capture`
      wrote a capture and printed GPU 6.95 ms (output 4.85). Object names did not show in the converted frame XML (they
      live in the resource chunks), so only the pass groups are verified in a capture. In headless Chrome (viewer option
      `labels=1`) the GPU objects carried `pipeline 0 (opaque, triangle-list)` and `texture 0 image0` ... `texture 4 image2`
      on DamagedHelmet with no validation message, and the lake rendered with every pass kind; the labels were not
      inspected with a browser capture tool (WebGPU Inspector is an extension).
  - [x] T12. Load-time asset diagnostics (ignored or required extensions, derived tangents, missing KTX2 package).
    - Delivered (2026-11-30): the reader collects facts in C# into `Scene.LoadNotes` (core `AssetNote`, `AssetNoteKind`):
      `IgnoredExtension` (in `extensionsUsed`, not implemented), `RequiredExtension` (supported), `DerivedNormals`,
      `DerivedTangents` (normal map without `TANGENT`: the shader's screen-derivative frame), `Ktx2Textures` (naming the
      native package) and `CompressedGeometry` (Draco primitives, meshopt buffer views). Both renderers report them on
      load through the diagnostics API: `UnsupportedExtension` (15, warning) and `AssetInfo` (16, info); a native renderer
      without a transcoder also reports one `Ktx2Unavailable` at load for KTX2 images. `sufficit-graphics inspect` prints
      the notes. A missing Draco package stays a read failure (`GltfException` naming the package): there is no scene to
      attach a note to. Oversized textures for the device are checked by the renderers, not the reader (leftovers below).
    - Evidence: `GltfLoadNoteTests` (a hand-written glTF with an imaginary extension, a required one, no normals, a normal
      map without tangents and a KTX2 image gives the five notes in order; their codes and severities; a clean round trip
      has none), `WebGpuDiagnosticTests` (codes 15 and 16). `inspect` on the visual models: DamagedHelmet and
      ClearCoatCarPaint note derived tangents, ClearCoatCarPaint its two required extensions. GPU tests that load glTF files
      now assert no warnings or errors (`NativeGpu.Problems`), since real assets legitimately carry info notes.
  - Validation of the second phase (2026-11-30, RADV on the maintainer's desktop and SwiftShader in headless Chrome; each
    item a separate commit, rebased on the concurrent C20 work and pushed after its own run): unit tier 764 passed in
    Debug and Release at the end (`FrameAllocationTests`, `TestCategoryTests` and `SourceLayoutTests` included); GPU tier
    40 passed in Debug and Release (8 skipped: sample tests and the RenderDoc capture, which ran separately with
    `SUFFICIT_GRAPHICS_RENDERDOC`); with `SUFFICIT_GRAPHICS_MODELS` the DamagedHelmet parity test passed; visual
    regression 10 of 10 at 0.00 mean difference after every executor change (no golden changed).
  - Third phase (2026-11-30), each item a separate commit:
    - [x] Leftovers: observable gauges and the device texture limit.
      - Delivered: `graphics.memory.resident` (bytes, `GpuMemory.Total`), `graphics.draws` and `graphics.instances` are
        observable gauges on the existing meter, one measurement per live renderer tagged `renderer` (`browser`,
        `native`) and `renderer.id`. Both renderers register in `WebGpuTelemetry.Track` (the registry the T7 note asked
        for) and leave on dispose; the callbacks run only when a listener collects, so frames are unaffected
        (`FrameBuilder.LastDraws` counts like the executors). Textures: the browser executor reports
        `device.limits.maxTextureDimension2D` once per device and the native renderer reads Dawn's limits; C#
        (`TextureSizeLimit`) halves encoded images until both sides fit and passes that size to the executor (the browser
        resizes in `createImageBitmap`, the native executor box-filters with `ImageHalving`); KTX2 files above the limit
        are replaced by a white texel. Each case raises `TextureTooLarge` (17, warning, texture id) and the memory estimate
        counts the uploaded size.
      - Evidence: `TextureSizeLimitTests` (halving, header-only decisions, KTX2 replacement, estimate, the box filter),
        `RendererGaugeTests` (a tracked renderer is measured with its tags and gone after untracking),
        `WebGpuDiagnosticTests` (code 17); GPU tests `NativeTextureLimitTests` on RADV: a 32768×2 green PNG gives one
        `TextureTooLarge` and no error, and the box renders green; the gauges of a native renderer equal its `Memory.Total`
        and `Draws` and disappear after `Dispose`. Headless Chrome (SwiftShader, limit 8192), checked with the T9 commit: a
        quad GLB with a 16384×4 green texture (from an OBJ through `convert`) printed `Warning TextureTooLarge: Texture 0
        (16384×4) exceeds the device's maximum texture size of 8192: it is uploaded at 8192×2`, drew the quad green and
        logged no WebGPU error.
    - [x] T13 overdraw and wireframe views.
      - Delivered: `DebugView.Wireframe` (17) and `DebugView.Overdraw` (18). Both need other GPU resources, so C# builds
        `GpuResources` for a `DebugGeometry` and both renderers reload the scene's resources (camera, environment and
        scene kept) when the view switches to or from them (`LoadResourcesAsync` / `LoadResources`; the browser frame takes
        the asynchronous path for it). Wireframe: `VertexStreams.Build(expand: true)` gives every triangle corner its own
        vertex in index order (indices 0..n-1), morph deltas follow the corners (`MorphVertices`), water grids and lines
        stay indexed; the vertex shader writes the barycentric corner from `vertex_index % 3`, the fragment shader draws
        about 1.5-pixel edges with `fwidth` over grey faces shaded by their facing (no line topology; cut-outs keep
        their holes through alpha-to-coverage). Overdraw: `createPipeline`/`CreatePipeline` take an `overdraw` flag (one/one
        additive blending, depth `always`, no depth writes) and the fragment adds one; the output pass maps the count to a
        heat ramp (globals `debug.y` 2: dark blue one, red eight or more). Viewer `debug=wireframe|overdraw`; the CLI's
        `render` gains `--debug <view>`.
      - Evidence: `DebugGeometryTests` (view to geometry, corner expansion, lines untouched, morph rows and water grids),
        `DebugViewTests` (words 17/1 and 18/2, a branch for each), GPU tests on RADV: `NativeWireframeOverdrawTests` (a box
        has amber edge pixels over more grey face pixels, and switching back to `None` gives the lit image again at mean
        difference 0.00; a second box hidden behind the first raises the centre from count one to two) and
        `NativeDebugViewTests` (all 19 views replay `TestScenes.Everything()` without a diagnostic). CLI on RADV:
        DamagedHelmet `--debug wireframe` showed its triangle mesh in amber over grey; the 100-tree forest `--debug overdraw`
        showed blue trunks and ground, cyan and yellow where canopies overlap and red where a dozen stack near the horizon.
        New visual scenarios `debug-wireframe` (DamagedHelmet) and `debug-overdraw` (100-tree forest): SwiftShader drew the
        same images as RADV, and all 12 scenarios passed at 0.00 mean difference, the new goldens reproduced on a second
        run. Unit tier 799 in Debug and Release, GPU tier 46 (8 skipped) in Debug and Release; under a load average of 90
        from another session `InstancingBenchmarkTests` (Debug) and `NativeTimingTests` (Release, a race between `GpuMs` and
        `Passes` while a readback lands) failed once and passed when rerun alone.
    - [x] T9 frame capture and replay (`.sgcap`).
      - Delivered: `FrameCapture` (public; format version 1, little-endian: magic `SGCAP\0\r\n`, version, sample count,
        shadow map size, source and adapter, then one record per executor call: texture, material, mesh, morph, pipeline,
        release, clear, environment, clear environment, frame, end; documented on the class) and the internal
        `FrameRecorder`. Recording starts with a snapshot of what the executor already holds, rebuilt from `GpuResources`
        and the uploaded environment (prepared again), then both renderers record each executor call as they make it and
        the next N packets, the first forced to carry every object slot. A renderer holds a recorder only while a capture is
        pending: steady frames pay one null check (`FrameAllocationTests` unchanged). Browser:
        `WebGpuRenderer.CaptureAsync(frames)` and `DownloadCaptureAsync` (the executor's new `download` export saves the
        bytes), and a "Download .sgcap" button in the expanded `<WebGpuDiagnostics>`. Native: `NativeRenderer.CaptureAsync`
        (completes during the next N renders or presents) and `Replay(capture)`, which replays the records call for call
        into an executor of its own (`NativeReplayTarget`) on the renderer's device and reads back the last frame. CLI:
        `sufficit-graphics replay file.sgcap out.png [--compare golden.png]` and `render ... --sgcap file.sgcap`.
      - Evidence: `FrameCaptureTests` (a snapshot of `TestScenes.Everything()` with an environment and two packets reads
        back record for record, packets byte-identical, the first full; wrong magic, another version, a truncated file
        and an impossible count are rejected; a capture needs a frame), GPU tests `NativeFrameCaptureTests` on RADV (two
        frames recorded mid-session replay in another renderer that never saw the scene at mean difference 0.00 against
        the live frame; a capture started before the load replays a wireframe frame exactly). CLI on RADV: DamagedHelmet
        `render --sgcap` (5.8 MiB) replayed at mean 0.00 against the rendered PNG. Headless Chrome (SwiftShader): the
        overlay's button downloaded `frame.sgcap` of DamagedHelmet (1 frame at 640×440, 5835 KiB, no console error), and
        `replay` on RADV drew the textured, IBL-lit helmet at mean 0.25 and 0.15% off against the browser golden, the same
        as the native/browser parity of that model. Unit tier 818 and GPU tier 48 (8 skipped) in Debug and Release, visual
        regression 12 of 12 at 0.00.
    - [x] T10 `<SceneInspector>`.
      - Delivered: `<SceneInspector Renderer="r" />` (opt-in Blazor component, no JavaScript): the node tree (expandable,
        a row limit `MaxNodes`, visibility checkboxes, badges for meshes, instances, lights, skins and hidden nodes), the
        selected node's local translation, XYZ Euler rotation in degrees, scale, world position, instances, light and
        primitives (triangles, vertices, attributes, morph targets, material), the scene's materials (base colour swatch,
        alpha mode, metallic and roughness sliders that edit the material live, each texture slot with its size and format
        read from the header), lights, material variant buttons and annotations. A click on the canvas (`Picked`) or on a row
        selects; the selected node's parts get an emissive `Material.Clone()` without the emissive map, and clearing the
        selection, a new scene or disposing the component puts the original back only where the clone is still assigned,
        so a variant chosen meanwhile stays; variant buttons and material edits rehighlight from the originals. The logic
        is in plain C# (`SceneInspection`); the component hooks `Picked` only while it exists and never polls (`↻` reads the
        scene again). Viewer option `inspector=1`.
      - Evidence: `SceneInspectionTests` (the highlight clone and its removal, a variant chosen while selected survives,
        the clone is registered by the next frame like any material edit, tree rows with expanded branches and the limit,
        ancestors expanded on selection, materials listed once without clones, transform, Euler at the 90° gimbal lock,
        primitive and texture readouts). Headless Chrome (SwiftShader), `model=DamagedHelmet.glb&annotations=1&inspector=1`:
        a click on the helmet selected `node_damagedHelmet_-6514` (rotation 90, 0, 0; 15,452 triangles, 14,556 vertices,
        normals, uv0), lit it orange with its details visible, listed `Material_MR` with its five 2048×2048 JPEG maps and
        the five annotations, and unticking its row took the frame to 0 draws, with no console error. The first browser run
        showed no highlight on this model: its emissive map multiplied the colour away, so the clone drops the map. Unit
        tier 829 and GPU tier 48 (8 skipped) in Debug and Release at a load average of 106; visual regression 12 of 12.
        `NativeTimingTests` was made to wait until late readbacks settle (it failed twice under that load).
    - [x] T11 WGSL hot reload.
      - Delivered: `WgslSources` (public): the module names (`scene`, `mipmap`, `output`, `equirect`, `prefilter`,
        `water`, `rain`, `bloom`), `Get` (built-in source for a sample count), `Export` to `<name>.wgsl` files (keeping edited
        files unless told to overwrite) and `Read` back. Both executors now take every module from one dictionary (the
        browser's `options.shaders`, the native executor's constructor). `WebGpuRenderer.ReloadShadersAsync(sources)` calls
        the executor's new `reloadShaders`, which abandons the executor, frees its resources and starts another on the same
        device (the device-lost and uncaptured-error handlers follow the device's current executor); C# then uploads
        everything again, as after a lost device. `NativeRenderer.ReloadShaders(sources)` recreates the native executor the
        same way (replays use the same modules). Missing names keep the built-in source; null restores all. Compiler
        messages arrive as `ShaderCompilation` diagnostics with module, line and column. Tools: `sufficit-graphics shaders
        <dir> [--samples] [--overwrite]`, `render ... --shaders <dir>`, the desktop sample's `--shaders <dir>`
        (`ShaderWatcher`: exports, watches `*.wgsl`, reloads on the render thread once a save settles) and the viewer's
        `shaders=<url>` (`ShaderPoller`: fetches `<url>/<name>.wgsl` every two seconds and reloads on change). `dotnet watch`
        on `WgslShaders*.cs` is not the loop: composed sources are cached.
      - Evidence: `WgslSourcesTests` (names and built-in sources per sample count, export, keep-or-overwrite, read, merge,
        unknown names), GPU test `NativeShaderReloadTests` on RADV (an output module painting magenta takes effect on the
        next frame with no diagnostic; a typo in the scene module gives `ShaderCompilation` errors naming `scene` and the
        typo's line and column, and the frame does not throw; `ReloadShaders()` gives the first image back at mean 0.00).
        An override whose entry point stopped using its bindings first drew black: the executor's bind groups no longer
        matched the derived layout, now documented. CLI on RADV: `shaders` wrote eight modules and `render demo:glass
        --shaders` with the output's green quartered drew the glass scene magenta. Headless Chrome (SwiftShader),
        `demo=glass&shaders=wgsl` with files swapped during the session: the tinted output reloaded within the poll, a
        broken one printed `Error ShaderCompilation: WGSL output error 529:12 expected ')'` in the status line and GPU time
        dropped to 0, and the original brought the normal image back after one late uncaptured error from the last broken
        frame. Desktop sample under Xvfb on lavapipe with `--shaders`: an edit saved at frame 172 printed `shaders
        reloaded` and the frames that followed (and the final capture) were tinted; swapping in a module exported for four
        samples into a one-sample run gave a `Validation` diagnostic about the depth binding's sample count, as expected.
        Unit tier 840 and GPU tier 49 (8 skipped) in Debug and Release, visual regression 12 of 12 at 0.00.
    - CI of the phase: every Linux gate passed and published, except the T10 commit, whose Release unit job failed
      `InstancingBenchmarkTests` (process-wide `GC.GetTotalMemory` deltas polluted by tests running in parallel; it now
      runs alone in `MemoryCollection`, 9775dad, whose CI and Pages runs were green). In the non-gating jobs every new
      GPU test passed on Metal and WARP; Metal still fails only the earlier `NativeDeviceRecoveryTests`.
- [x] C19. Configurator: material variants and annotations (2026-11-30). Gaps 1 and 2 of
  [RESEARCH-RENDERER-COMPARISON.md](RESEARCH-RENDERER-COMPARISON.md).
  - `KHR_materials_variants`: `Scene.MaterialVariants` (names), `MeshPrimitive.VariantMappings`
    (`MaterialVariantMapping`: material, variant indices, name), `Scene.SelectVariant(int | string?)`,
    `ResetVariant()`, `ActiveVariant`, `MeshPrimitive.DefaultMaterial` and `MaterialFor(variant)`. The reader reads the
    root variants and the per-primitive mappings (and accepts the extension as required); the writer writes them, stores
    the default material as `material` while a variant is selected, and merges punctual lights and variants into one root
    `extensions` object.
  - Switching is cheap: `GpuResources` registers every variant's materials (and their textures and pipelines) at load
    and `Collect` keeps them, so a switch uploads nothing. `FrameBuilder.Sync` hashes material assignments apart from the
    structure: a reassigned material only rebuilds the part table, without flattening the nodes, so no object entry is
    sent again and later steady frames allocate no more than before the switch.
  - Annotations: `Scene.Annotations` (`Annotation`: name, node, local position, optional local normal, `Occlude`,
    `Visible`, `Tag`; `Annotation.FromHit` from a pick), projected by `AnnotationLayout` in the core into
    `AnnotationPlacement` (x, y from the top left, depth, `AnnotationVisibility`). Facing: a dot product with the normal
    through the inverse transpose, every frame. Occlusion: `Scene.IsOccluded`, an allocation-free any-hit segment test
    (bind pose for skinned meshes, blended and transmissive materials see-through, back faces of single-sided materials
    skipped), run only for annotations whose anchor or camera moved since their last test, `OcclusionTestsPerFrame` (2)
    in turn, with cached primitive bounds; a still view tests nothing, and geometry that moves alone needs
    `Invalidate()`. Trade-off chosen over a GPU depth read-back: no extra pass or asynchronous latency, exact for the C#
    scene, but a verdict can lag by a few frames while orbiting with many annotations.
  - Browser: `<WebGpuView AnnotationTemplate OnAnnotationClick>` renders the HTML once in an overlay next to the canvas;
    each drawn frame the executor (`sufficit-graphics-webgpu-annotations.js`) reads the placements (synchronous
    `FrameExports.Annotations` on WebAssembly, `OnAnnotations` otherwise) and writes only the elements that moved:
    `translate`, `data-visible`, `data-state`, opacity `--sg-annotation-hidden-opacity`. Without a template or
    annotations the overlay does not exist and nothing is asked or computed. The packet is unchanged; the native executor
    has no DOM, so desktop applications call `AnnotationLayout` themselves.
  - Viewer: `variant=<name|index>` and a Variant selector when the model has variants; `annotations=1` places five
    hotspots by casting rays at the model (`ConfiguratorDemo`), numbered dots that open their label when clicked.
  - Evidence:
    - Headless Chrome (SwiftShader), MaterialsVariantsShoe: the default variant renders the blue "midnight" shoe,
      `variant=beach` a pink knit with dark laces, `variant=street` a black shoe with red stripes, no console errors.
      With `annotations=1`, three numbered hotspots sit on the visible side and the far ones report `facing-away`;
      clicking the first opened "Front left" and the status line showed it. DamagedHelmet: three hotspots on the visor
      and dome, two hidden; after a 100° drag the hidden set changed accordingly.
    - Native (lavapipe): `NativeVariantTests` turns a box red, green, blue and back with no validation message; the
      three shoe variants differ by a mean of 7.2 to 12.2 levels.
    - Render Fidelity, the four variant models at their default variant: MaterialsVariantsShoe -19.86, GlamVelvetSofa
      -16.17, SheenChair -18.15, DragonAttenuation -12.31 dB, identical to the previous run.
    - Visual regression: all ten scenarios (with the C18 debug views) at a mean difference of 0.00.
    - Tests: `MaterialVariantTests`, `GltfVariantTests`, `GltfVariantSampleTests` (the four Khronos models: every
      variant switches, read, write and read keeps variants, mappings and defaults; samples added to
      `fetch-samples.sh`), `WebGpuVariantTests` (no upload, no object resent, no extra allocation), `AnnotationTests`
      (projection, facing, node transforms, occlusion spread over frames, no allocation over 100 orbiting frames with
      12 annotations), `SceneOcclusionTests`, `NativeVariantTests` (Gpu, Samples). After rebasing on C18: unit tier 668 in Debug and Release;
      Gpu and Samples 73 passed (8 Blender skipped) in Debug and Release on lavapipe.
  - Limitations: occlusion ignores morph targets and skinning poses; annotations added or removed need a re-render of
    the view; variant materials stay resident (GPU memory for every variant's textures, by design for instant switches).
- [x] C20. Viewer gaps (2026-11-30): gaps 3 and 4 of
  [RESEARCH-RENDERER-COMPARISON.md](RESEARCH-RENDERER-COMPARISON.md) and lazy shadow maps.
  - [x] V1. `EXT_mesh_gpu_instancing` (2026-11-30). Core: `Node.Instances` (`NodeInstances`: per-instance translation,
    rotation and scale applied in the node's space, `Set` bumps `Version`, `Matrix(i)`), `Node.InstanceWorldMatrix(i)`.
    A node with instances draws its mesh once per instance and not at the node (children are not instanced). Reader:
    TRANSLATION, ROTATION (float or normalized) and SCALE accessors, the extension accepted as required; writer: one
    float accessor per non-default component, merged with `KHR_lights_punctual` in the node's `extensions`.
    - Renderer, no node per instance: `RebuildParts` creates one part (`Item`) per (node, primitive, instance), with its
      own persistent slot (`SlotKey` gained the instance index), so the parts join the existing batching, culling,
      shadow, tint and mirror passes unchanged. `Collect` keeps an instance's pose (model, normal matrix, bounds) while
      neither the node nor its instance moved (`NodeInstances.Version`), so a still set costs one depth per instance per
      frame; `WriteSlots` resends only moved instances (`Item.Moved`). The structure hash covers the `Instances` object
      and its count. The packet, both executors and the WGSL are unchanged.
    - Measurements (`InstancingBenchmarkTests`, Release, 10,000 two-primitive trees, a busy machine at load 20): as
      nodes 2.5 to 2.7 ms per still frame and 1.8 to 2.5 ms orbiting; as instances 1.2 to 1.4 ms and 1.3 ms. Both send
      2 draws, a 3,480 KiB first packet and a 43 KiB quiet packet (identical object entries), allocate 336 bytes per
      frame, and hold 26.9 MiB (nodes) against 21.5 MiB (instances) of managed memory for scene and builder.
    - Picking, annotations and occlusion work on instances: `Scene.Raycast` tests each instance and reports
      `RayHit.Instance`; `Annotation.Instance` (set by `FromHit`) makes the anchor follow its instance; `IsOccluded`,
      `ComputeBounds` and `CountTriangles` include every instance.
    - Evidence: `WebGpuInstancingTests` (same draws, instances, shadow draws and model matrices as one node per
      instance; one moved instance resends 2 objects; replacing, emptying, removing and hiding the instances; 2,000
      instances allocate nothing per steady frame; picking, annotation and occlusion), `GltfInstancingTests` (round
      trip, defaults left out, SimpleInstancing's 125 cubes: first untransformed, last at (10, 10, 10) scaled by 2),
      `NativeInstancingTests` (36 instances render identically to 36 nodes on lavapipe: mean difference 0). The
      browser viewer renders SimpleInstancing's 5x5x5 grid of turned and scaled cubes (before: one cube). A hidden part
      that moved while hidden now rebuilds its entry when shown again (also for plain nodes).
      Visual regression (with V2, V3 and C18 T3/T6): all ten scenarios at a mean difference of 0.00. Unit tier 723 in
      Debug and Release; Gpu and Samples 83 passed (8 Blender skipped) in Debug and Release on lavapipe.
    - Limitations: changing an instance count or replacing `Instances` rebuilds the part table; instanced skinned
      meshes use the skinned bounds moved through the instance; custom `_` attributes are ignored.
  - [x] V2. `KHR_materials_diffuse_transmission` (2026-11-30). `Material.DiffuseTransmissionFactor`,
    `DiffuseTransmissionTexture` (A), `DiffuseTransmissionColorFactor` and `DiffuseTransmissionColorTexture` (RGB, sRGB);
    the reader accepts the extension (also when required) and the writer writes it. The material block carries colour
    and factor in floats 52 to 55 and two more texture slots (18, 19: 20 slots), sharing the five extension units. WGSL,
    after the glTF Sample Viewer: the diffuse lobe keeps `1 - factor`; light from behind adds a Lambertian BTDF in the
    transmission colour, weighted by the dielectric share, `1 - transmission` (specular transmission wins) and the
    transmittance at the view angle, attenuated by `KHR_materials_volume` through the thickness; image-based light adds
    the irradiance from `-n` (the hemisphere fallback its opposite side). A backlit point looks its shadow up with the
    normal offset towards the light (`-geometric`), so a thin sheet does not shadow its own transmission.
    - Native (lavapipe): a blue sheet lit only by a sun behind it is black at factor 0 and orange (238, 117, 22) at
      factor 1 with an orange transmission colour (`NativeDiffuseTransmissionTests`); the Teacup renders with no
      validation message.
    - Khronos samples (DiffuseTransmissionTest, Teacup, Plant; added to `fetch-samples.sh`) read and round-trip
      (`GltfDiffuseTransmissionTests`). Rendered with `tools/fidelity/render.mjs` (lightroom HDR, fidelity preset):
      the test chart goes from teal towards the white of the studio behind it as the factor grows, towards red with the
      red colour factor, shows the stripes of the strength texture and the Khronos logo of the colour texture; the
      Plant's leaves pick up the red of their colour texture where the studio lights them from behind.
    - Render Fidelity has no diffuse transmission scenario, and its Sample Viewer harness needs a build that is not
      available here, so there is no dB figure for these models. Regression check on six material scenarios: TransmissionTest
      -14.61, DamagedHelmet -13.37, SheenChair -18.15, ClearCoatTest -10.44, DragonAttenuation -12.31,
      TransmissionRoughnessTest -17.40 dB, identical to the previous run. Visual regression: all ten scenarios at 0.00.
      Unit tier 684 in Debug and Release; Gpu and Samples 79 passed (8 Blender skipped) in Debug and Release.
    - Limitation: the BTDF is lit by the punctual lights and the irradiance behind the surface; there is no subsurface
      blur, as in the Sample Viewer.
  - [x] V3. Lazy shadow-map allocation (2026-11-30). `FrameBuilder.UpdateShadowResidency` decides per frame which shadow
    arrays the executors hold (`ShadowTarget`: cascades, spot, point, tint). An array is allocated on the first frame a
    pass draws into it, kept while idle for `ShadowReleaseFrames` (120, about two seconds, so a light leaving the view
    briefly does not reallocate), and released on the next frame when turned off (`Shadows`, a zero `SpotShadows` or
    `PointShadows` budget, `TransmissiveShadows`). The header carries the decision with no new word: a layer capacity of
    0 in [25], [26] or [29] or a tint size of 0 in [34] releases the array, and both executors (`shadowTargets`,
    `shadowView`, `tintTargets`; `ShadowTargets`, `ShadowView`, `TintTargets`) bind the 1x1 depth stand-in in its place
    and rebuild group 0 and the output group. `GpuMemoryEstimator.ShadowMaps` reads the same state, so `GpuMemory`
    follows the allocation.
    - DamagedHelmet at 640x440 (native, lavapipe): 192 MiB before (60 MiB of shadow arrays: four 2048 cascades, twelve
      512 point faces, four 1024 spot layers); now 163.7 MiB with the default sun (32 MiB, the cascades only) and
      131.7 MiB with the fidelity preset (0 MiB, shadows off).
    - Toggling at runtime (`NativeShadowResidencyTests`, lavapipe): shadows off releases everything on the next frame
      (estimate 0), spot budget 0 and transmissive shadows off release their arrays, and turning everything back gives the
      same estimate (48 MiB for `TestScenes.Everything` at map size 1024) and the same image (mean difference 0.000),
      with no validation message. `ShadowResidencyTests` (unit): first use, immediate release when turned off, release
      after 120 idle frames and reallocation, tint layers.
    - Visual regression: all ten scenarios at a mean difference of 0.00, including the resize round trip and its
      validation-warning check. Unit tier 678 in Debug and Release; Gpu and Samples 74 passed (8 Blender skipped) in Debug
      and Release on lavapipe.
    - Limitation: the first frame that needs an array allocates it (32 MiB for the cascades) on that frame.
- [x] C21. Mobile GPU performance (2026-11-30). On a Samsung Galaxy A51 (Exynos 9611, Mali-G72 MP3 "arm bifrost",
  Android 13, Chrome 158, timestamp queries on) a full-screen canvas (1079x1706 at a pixel ratio of 2.625) ran
  DamagedHelmet at 1 fps: the opaque pass took 1 to 2 s (980 ms on a cool phone, 1,900 to 2,100 ms after a few minutes),
  about 400 ns per pixel or more, while the phone shades a trivial full-screen triangle at 1.6 ns per pixel.
  - Method: the phone's Chrome driven over CDP (`adb forward ... chrome_devtools_remote`, puppeteer), the viewer served
    through `adb reverse`, opaque-pass GPU time read from the status line. Shader variants were exported with
    `sufficit-graphics shaders`, edited and loaded with `shaders=<url>` (hot reload), each measured three times after
    it settled. Baseline page (2.2 Mpx, one full-screen draw into rgba16float): constant colour 3.4 ms, one texture sample
    4.6 ms, 20 samples 28.4 ms, 20 samples through the extension `switch` 31.1 ms, the same switch without sampling
    21.3 ms, 16 taps from a `var<private>` Poisson array 18.1 ms, 64 dependent `sin` on a vec4 169 ms.
  - Bisect, DamagedHelmet, opaque pass in ms (same session, 1079x1706):

    | Variant of the scene fragment shader | Opaque ms |
    |---|---|
    | built-in (every path) | 2,135 |
    | return a constant at the top of `fs` | 8.3 |
    | the five core samples only | 17 |
    | all 20 samples (15 through the extension units) | 78 |
    | everything before lighting (with the alpha `discard`s) | 315 |
    | the same without the two `discard`s | 123 |
    | built-in without the `discard`s | 1,420 |
    | built-in without extension sampling (`extSample` returns 1) | 771 |
    | ... and without the `discard`s | 514 |
    | ... and without the local-light loop (the helmet has no local light: 0 iterations) | 193 |
    | ... and without transmission and diffuse transmission (not executed) | 337 |
    | ... and without the directional light loop | 341 |
    | ... and without iridescence (not executed) | 420 |
    | ... and without IBL | 446 |
    | ... and without the cascade lookup | 527 |
    | specialised (every feature bit clear; `override` or `const`) | 52 |

  - Root causes. (1) The uber-shader: code that never runs still costs. Mali sizes the registers (and spills) of a
    shader for its largest path, so the local-light loop with its 16-tap Poisson shadows and transmissive tint lookups
    tripled the cost of every pixel of a scene without a single local light, and each extension layer added its share.
    (2) The alpha-cut and mirror-plane `discard`s were compiled into every pipeline, which turns off early depth testing
    and forward pixel kill on tile-based GPUs (315 ms against 123 ms with the same work). (3) The pixel ratio: 2.625
    shades 1.72 times the pixels of 2 for no visible gain on a 6.5-inch screen.
  - Fix: compile-time specialisation. `ShaderFeatures` (C#) has one bit per optional path: `Mask`, `ClipPlane`,
    `ExtensionTextures`, `Transmission`, `DiffuseTransmission`, `Clearcoat`, `Sheen`, `Iridescence`, `Anisotropy`
    (material) and `LocalLights`, `LocalShadows`, `ShadowTint`, `DebugViews` (scene). WGSL gets `override features: u32
    = 0xFFFFFFFFu`, a `const F_*` per bit generated from the enum and `feature(bit)` guards around those paths (the
    default keeps everything: mirror pipelines and the shadow entry points). `ShaderFeatureSet.Of(material)` is part of
    the pipeline key (materials with other features get their own pipeline; an edited material gets a new one through
    the existing refresh); the scene bits travel in a new header word 41 (`HeaderWords` 42), computed from facts that
    do not flicker: visible local lights, resident spot or point shadow arrays and tint layers (residency keeps them for
    120 idle frames) and the debug view. Both executors keep each pipeline's arguments, compile it with
    `features = material | scene` once the first packet arrives, and compile every scene pipeline again only when word
    41 changes (`sceneShaderFeatures`/`SceneFeatures`). Frame captures record the material features (format version 2).
    A clear bit only removes code that had no effect, so the images are unchanged.
  - Fix: `WebGpuViewOptions.MaxPixelRatio` (default 2; 0 or less: the screen's own), sent by C# at creation; the executor
    caps `devicePixelRatio` with it when sizing the canvas (CSS size and picking unchanged). Viewer: `dpr=`. Desktops and
    laptops up to a ratio of 2 are unaffected. DamagedHelmet on the phone, whole frame: ratio 2.625 GPU 190 ms (5 fps),
    2 117 ms (8 to 9 fps), 1.5 68 ms (15 fps).
  - Phone, before (main `af2fc0c`) and after, default options, GPU ms per frame and fps:

    | Scene | Before | After |
    |---|---|---|
    | DamagedHelmet | 2,040 ms (opaque 1,895), 1 fps | 117 ms (opaque 35), 9 fps |
    | forest, 20 trees | 1,594 ms (opaque 1,485), 1 fps | 93 ms (opaque 27), 10 fps |
    | lights (8 lights, spot and point shadows) | 5,170 ms (opaque 5,042), 0 fps | 229 ms (opaque 152), 4 fps |
    | DamagedHelmet, `debug=basecolor` | opaque 270 ms | opaque 25 ms |

    Same pixel ratio for the shader alone (2.625): helmet opaque 2,000 to 52 ms, forest 1,485 to 45, lights 5,042 to 240.
  - What is left on the phone: SSAO in the output pass, 55 to 60 ms at a ratio of 2 (5 ms without it; `ao=0` gives the
    helmet 16 fps). It is work that runs (17 depth loads and matrix products per pixel), not a compiler artefact, and
    is not affected by MSAA; a half-resolution or fewer-tap mobile mode is the next step. In the lights demo, local
    shadows cost 50 ms of the 148 ms opaque pass (4 Poisson taps instead of 16: 134 ms; a `const` disc: no change), the
    rest is the shading of up to eight lights per pixel.
  - Desktop non-regression and gains: every one of the 86 Render Fidelity scenarios renders byte for byte the same PNG
    before and after (SwiftShader, `tools/fidelity/render.mjs` driven for both builds into separate directories), so
    every dB figure in [FIDELITY-RESULTS.md](FIDELITY-RESULTS.md) stands. `tools/bench/gpu-bench.mjs --gpu real
    --uncapped` on the AMD RDNA 2 integrated GPU, 1280x720, opaque pass before and after: forest of 2,000 trees 7.75 to
    3.72 ms (87 to 119 fps), lake 3.46 to 1.47, night 3.40 to 1.48, 104 lights 12.77 to 5.04, 260 lights 25.53 to
    10.04 ms (24 to 38 fps), live 3.31 to 1.41, DamagedHelmet 3.70 to 1.72 ms (89 to 125 fps); the other passes are
    unchanged. A second run of the new build gave live 125 fps (the first run's 56 fps came while the fidelity renders
    still loaded the machine).
  - Evidence: `ShaderFeatureTests` (material bits, one pipeline per feature set, header word 41 from the scene, every
    bit declared and used in WGSL), `PacketGoldenTests` regenerated (every packet 4 bytes longer: the new header word;
    nothing else changed), `GpuTimingTests` (42 header words). After rebasing on the worker host (whose channel,
    `sufficit-graphics-webgpu-host.js` and `ExecutorOptionsJson` carry the features and `maxPixelRatio` too): unit tier
    882 in Debug and Release; Gpu and Samples 98 passed (8 Blender and the RenderDoc test skipped) in Debug and Release
    on lavapipe, with the DamagedHelmet parity test. Visual regression: all twelve scenarios at a mean difference of 0.00 (`debug-overdraw`,
    `debug-wireframe`, `alpha-cutout`, `dispersion`, `glass-shadows` and `many-lights` exercise the feature bits).
  - Limitations: turning on a scene feature (the first local light, local shadows, transmissive shadows, a debug view)
    compiles the scene pipelines again on that frame, a visible hitch on a phone; scenes with many distinct feature
    sets compile more pipelines at load. `MaxPixelRatio` is browser-only (the native renderer renders at the size it is
    given). C22 removes the compile hitch.
- [x] C22. Mobile ambient occlusion and pipeline compile hitches (2026-11-30), the two items C21 left open. Same phone
  and method as C21 (Galaxy A51, Mali-G72 MP3, Chrome 158, CDP over `adb`, full-screen canvas 822x1300 at the default
  pixel ratio cap of 2); builds compared interleaved, because the phone runs about 1.5 times slower once warm.
  - Ambient occlusion is a pass of its own (`RenderPassKind.AmbientOcclusion`, pass graph operation `Occlusion` whose
    argument is the resolution divisor) into an `rg16float` target: occlusion in red, the surface's view depth in green.
    The `occlusion` WGSL module (new in `WgslSources`) is the former output-pass code with a sample count from the
    globals (`ao.z` divisor, `ao.w` samples; 0 means no pass). The output pass reads the target: a load at full
    resolution; below it the four nearest texels bilinearly, and only where their view depths differ by more than 5%
    (an edge in the footprint) also weighted by the distance to this pixel's depth, so contact shadows do not leak across
    silhouettes. View depth comes from the last row of the inverse matrix (four products). C# decides everything:
    `SceneLighting.AmbientOcclusionQuality` (`High`: full resolution, 12 samples; `Medium`: half, 12; `Low`: half, 6;
    `Automatic`, the default: `Medium` on mobile adapters, `High` elsewhere). `OcclusionSettings.IsMobileAdapter` reads
    the adapter description the executor reports (ARM, Mali, Qualcomm, Adreno, Imagination, PowerVR), asked once at
    creation and after device recovery. A raw debug view or a strength of 0 sends no pass. The memory estimate counts the
    target. Viewer: `aoq=`. Both executors and the worker host (which builds the same executor) run it.
  - Upsampling variants on the phone (DamagedHelmet, output pass ms through `shaders=` hot reload, same session): nearest
    texel 7.6, plain bilinear 8.9, depth-weighted with world positions 11.0, depth-weighted with the view depth 10.4,
    edge-only depth weighting (kept) 9.0. The occlusion pass at half resolution: 13.6 ms with 12 samples, 7.7 with 6;
    at full resolution 46 ms.
  - Phone, `main` (`008e905`) against C22, default options, GPU ms per frame and fps (warm phone):

    | Scene | Before | After |
    |---|---|---|
    | DamagedHelmet | 115 ms (opaque 34, output with SSAO 58.5), 10 fps | 71 ms (opaque 36, occlusion 13.6, output 8.8), 13 fps |
    | forest, 20 trees | 93 ms (output 54), 10 fps | 64 ms (occlusion 11.7, output 8.9), 15 fps |
    | lights (8 lights, spot and point shadows) | 146 ms (output 53), 6 fps | 113 ms (occlusion 10.2, output 8.7), 9 fps |
    | DamagedHelmet, `aoq=low` | | 69 ms (occlusion 7.7, output 9.3), 14 fps |
    | DamagedHelmet, `ao=0` | | 62 ms (output 6.9), 16 fps |

    On a cool phone (start of the session) `main` ran the helmet at 15 to 16 fps (output 37 ms) and at 29 to 31 fps with
    `ao=0`.
  - Desktop, `tools/bench/gpu-bench.mjs --gpu real --uncapped` on the AMD RDNA 2 integrated GPU at 1280x720 (default
    `High`, so desktop quality is unchanged): DamagedHelmet output 3.61 ms before, occlusion 2.82 plus output 0.65 after
    (155 fps both); `aoq=medium` 1.14 plus 0.71 (210 fps), `aoq=low` 0.66 plus 0.70 (233 fps), `ao=0` 282 fps. Night: output
    13.65 ms before, 11.01 plus occlusion 2.99 after (the output shader lost the occlusion code). Other scenes within noise.
  - Quality: the twelve visual regression scenarios stay at a mean difference of 0.00 (SwiftShader is not a mobile adapter,
    so `Automatic` is `High`; full-resolution occlusion through the target is identical to 8 bits). Against `High` on five
    scenes with occlusion (forest, glass, alpha cutout, helmet, lights at 640x520): `Medium` 0.12 to 0.88 mean (alpha
    cutout 0.88, helmet 0.38), `Low` 0.18 to 1.29. Zoomed crops of the cutout panels and the helmet show the same contact
    shadows, slightly smoother noise and no halo at silhouettes; the goldens were not updated.
  - Pipeline compile hitch. Scene pipelines are kept per variant of the scene's shader features (header word 41). The
    first packet of a load compiles its variant before drawing, as before; afterwards a new value compiles with
    `createRenderPipelineAsync` (natively `Device.CreateRenderPipelineAsync`, collected after Dawn's events each frame)
    while frames keep drawing with the pipelines in use, or with the smallest ready variant that includes the new bits
    (a set bit only adds code without effect), and swaps in when every pipeline is ready. Up to four variants stay, so
    switching back is immediate. New header word 42 (`HeaderWords` 43) has the likely bits, decided in C#
    (`ShaderFeatureSet.Likely`): local lights when the scene has a point or spot light, visible or not, and local shadows
    when such a light can get a shadow budget; the executors compile `[41] | [42]` in the background after the load, so
    turning such a light on swaps pipelines. A native offscreen `Render` compiles a missing variant synchronously (it must
    return exactly the frame asked for); a window (`Present`) behaves like the browser. Compile times:
    `WebGpuRenderer.PipelineCompilations`, `NativeRenderer.PipelineCompilations` (`PipelineCompilation`: features,
    pipelines, ms, background), the `graphics.pipelines.compile` histogram and a "Pipelines" row in the expanded
    `<WebGpuDiagnostics>`; the JS executor sends them as the `pipelines` fact, which is not a diagnostic.
  - Hitch on the phone: DamagedHelmet, the overlay's debug-view picker switched between `BaseColor` and `None`, worst
    `requestAnimationFrame` interval in the 4 s after the switch. Chrome caches compiled pipelines across sessions, so
    each run loads a scene module with a unique comment (`shaders=`) to measure a cold compile. `main`: 433, 217 and
    600 ms on the first switch to `BaseColor` (steady frame 117 ms), 216 to 233 ms on every switch back. C22: 167, 150
    and 117 ms on the first switch (steady frame 83 ms, never more than two frames), 150 ms back; the background compile
    of the debug variant took 861 ms. A later switch without any compilation once took 366 ms, as `main` did (350 ms):
    that is not a pipeline compile. Natively on lavapipe a hidden point light's variant compiled in the background in
    15 ms, and the frame that turned it on compiled nothing and matched an exact render byte for byte.
  - Evidence: `OcclusionPassTests` (divisor and samples per quality and adapter, no pass for raw views, the fidelity preset
    or strength 0, adapter recognition, memory), `ShaderFeatureTests.HiddenLocalLightsAreLikelyFeatures`,
    `NativePipelineVariantTests` (offscreen exactness, background preparation), `PassGraphTests`, `GpuMemoryTests`,
    `NativeMemoryTests`, `WgslSourceTests` (the `occlusion` module, single and multisampled), `PacketGoldenTests`
    regenerated (every packet 76 bytes longer, header word 42 and the occlusion entry, or 4 where the frame has no
    occlusion; nothing else changed). Unit tier
    921 passed in Debug and Release (`FrameAllocationTests` included); Gpu and Samples 100 passed, 9 skipped (8 Blender
    and the RenderDoc test) in Debug and Release on lavapipe, with the DamagedHelmet parity test; visual regression
    twelve of twelve at 0.00.
  - Limitations: switching a debug view on draws the shaded scene for the frames its variant compiles (under a second on
    the phone); debug views and transmissive tint are not prepared ahead of time. In the browser the time reported for the
    first variant of a load only covers the `createRenderPipeline` calls (Chrome compiles in the GPU process). `Automatic` decides from the adapter
    name only; a fast mobile GPU or a 4K desktop canvas keep the default of their class. The half-resolution pass still
    reads 17 depth texels per pixel; a depth mip or view-space samples would cut it further on the phone.
- [x] C23. Mobile quality profile, dynamic resolution and half precision (2026-11-30). Same phone and method as C21 and C22
  (Galaxy A51, Mali-G72 MP3 "arm bifrost", Chrome 158, CDP over `adb`, canvas 822x1300 at the pixel ratio cap of 2). The
  phone drifts from cool to hot within minutes (the helmet's GPU frame went from 41 to 74 ms with nothing changed), and on
  this tiler the timestamps of adjacent passes overlap (cascade shadows and opaque trade milliseconds between samples), so
  builds and options were interleaved and compared by the sum of those two passes.
  - Quality in one place: `RenderQualityDecision` (C#) turns the options and the adapter's facts into a `RenderQuality`
    once at creation. The executor's new `adapterFacts()` (also exported by the worker host, `WorkerExecutorInterop.AdapterFacts`)
    reports the adapter description and optional features before a device exists; C# picks the `DeviceClass`
    (`WebGpuViewOptions.DeviceClass`, `Automatic` by `OcclusionSettings.IsMobileAdapter`) and, on a mobile GPU, replaces
    the cost-related options with `WebGpuViewOptions.Mobile` (`MobileQuality`): MSAA 4, cascade shadow map 1024 (desktop
    2048), at most 2 cascades, 4 bloom levels (6), pixel ratio cap 2, automatic AO `Medium`, half precision off, dynamic
    resolution at 30 fps from 50% to 100%. Every value is overridable (one property, `Mobile = null`, or a forced class).
    The executor is created with the applied options (sample count, shadow size, pixel ratio, the f16 scene module and the
    `features` it should ask for); `FrameBuilder.Quality` caps the cascades (`CascadeShadows.MaxCount`), sets the bloom
    levels and what `AmbientOcclusionQuality.Automatic` means (`OcclusionSettings.Of` now takes that quality). Reported in
    `WebGpuRenderer.Quality` (`Summary`), `WebGpuStats.Quality` and `RenderScale`, a "Quality" row of the expanded
    `<WebGpuDiagnostics>` and the viewer status line (`quality ...`, `scale n%`). `NativeRenderer.Quality` reports the
    native renderer's (its options as they are; no mobile profile, no dynamic resolution). Viewer: `device=`, `f16=`,
    `dynres=`, `shadowsize=`; `preset=fidelity` sets `Mobile = null`, no f16 and no dynamic resolution.
  - Mobile profile against the desktop options on the phone (helmet, dynamic resolution off, the same AO quality, two
    rounds): cascade shadows plus opaque 40.9 ms against 44.4, GPU frame 70 against 76 ms; the bloom levels save little
    (6.0 against 6.3 ms, they are small).
  - Dynamic resolution: `RenderScale` (C#, allocation-free) measures the time between frames (the `seconds` of every
    frame) and moves the render scale in whole steps of `DynamicResolution.Step` (0.125) between `MinScale` and `MaxScale`:
    down when the smoothed frame time is 15% over `TargetFrameTime` after the last change settled (4 frames ignored, 20
    averaged), up when the time predicted at the next size (scaled by the pixel ratio) is 15% under it after 60 frames;
    a step down that did not make frames 8% faster is undone and the scale stays at or above it for 600 frames (a frame
    bound by something else). New header words 43 and 44 (`HeaderWords` 45) carry the render size (0: the canvas size).
    Both executors size depth, MSAA, HDR, the opaque copy, mirror, bloom and occlusion targets to it (`renderTargets` in
    JS, `RenderTargets` natively, reallocated only when a step changes the size) and the output pass scales the scene up
    to the canvas with a second pair of entry points, `vsOutputScaled`/`fsOutputScaled` (bilinear HDR, depth, occlusion and
    bloom read at the matching render position), compiled on first use. `fsOutput` stays textually identical to C22: C#
    writes both fragment entry points from one template, because a shared WGSL function and an extra varying made the
    full-resolution output pass about 1 ms slower on the Mali. Off on the desktop by default.
  - Phone, `main` (`fa963d3`) against C23 defaults, GPU ms per frame and fps (warm phone, interleaved; final build):

    | Scene | `main` | C23, dynamic resolution off | C23 default |
    |---|---|---|---|
    | DamagedHelmet | 68 to 78 ms (cascades plus opaque 43.5, output 9.0), 13 fps | 65 to 70 ms (cascades plus opaque 40.2, output 8.9), 14 fps | 31.6 ms at 50% (cascades plus opaque 18.5, output 8.5), 30 fps |
    | forest, 20 trees | 63 to 65 ms, 15 to 16 fps | 59 ms, 16 fps | 27 ms at 50%, 34 fps |
    | lights (8 lights, local shadows) | 182 to 189 ms (opaque 150), 5 fps | 183 to 187 ms, 5 to 6 fps | 81 ms at 50% (opaque 52), 12 fps |

    Stability, helmet, C23 default, status line every 2 s for 70 s: 100% to 50% within 6 s of the first frame (88%, 63%,
    50%), then 28 to 30 fps for 50 s with a single 22 fps sample and no further change of scale; `main` held 13 fps (GPU
    67 to 80 ms). The lights demo cannot reach 30 fps even at 50% and stops there. At 50% the full-resolution output pass
    (8.5 to 9.4 ms) is the largest single cost: the same scene with a canvas at a pixel ratio of 1 (`dpr=1`, the compositor
    scales up) took 25 ms and ran at 38 fps, against 32 ms through `fsOutputScaled`. Shrinking the canvas instead of the
    render targets is the next step if more headroom is needed (done in C24).
  - Half precision: `WgslShaders.SceneHalf` is the scene module with `enable f16` and the BRDF's Fresnel and diffuse terms
    and the split-sum IBL colour terms in f16 (`BrdfHalf`); GGX D and visibility (whose peak exceeds the f16 range on
    smooth surfaces), directions, positions, depth, shadow lookups and radiance stay f32. Chosen per device by C#
    (`WebGpuViewOptions.HalfPrecision`, `MobileQuality.HalfPrecision`, `NativeRendererOptions.HalfPrecision`) and used only
    when the adapter has `shader-f16` (the A51 has it; the executor asks for it through the `features` option and
    `NativeRenderer.HalfPrecision` says whether it is in use). Measured on the A51 it is slower: a hot-reload experiment
    gave opaque 32.5 to 33.3 ms against 32.8 to 33.8 (noise), and the built module, interleaved four times, cascade shadows
    plus opaque 43.6 ms against 40.1 (8% slower; the conversions at the boundaries cost more than the packed arithmetic
    saves). A bisect of the opaque pass (hot-reload, helmet, warm phone) explains why: 34 ms in total, 23.5 without the
    cascade lookups (3x3 PCF, two cascades in the blend band), 22 without the BRDF and IBL, which are mostly their three
    texture samples (BRDF LUT, specular and irradiance cubes); the arithmetic f16 can speed up is about 1 ms. Half
    precision is therefore off by default on both classes and kept as an option. Image: phone canvas captures of the helmet
    (fixed camera, `still=1`, no bloom) differ by a mean of 0.013 levels and at most 2 between f16 and f32 (two f32
    captures: 0.000); natively on lavapipe 0.012 (`NativeQualityTests`).
  - Desktop: unchanged by default (`Desktop` class, the options as they are, no f16, no dynamic resolution, the same WGSL
    for every module except the added scaled entry points). `tools/bench/gpu-bench.mjs --gpu real --uncapped` on the AMD
    RDNA 2 integrated GPU at 1280x720, `main` against C23 (machine load about 10): DamagedHelmet 131 and 122 fps (output
    0.66 and 0.71 ms), forest 115 and 109, 104 lights 77 and 68, 260 lights 48 and 57, night 52 and 54: within the run-to-run
    noise of a loaded machine, with the same passes. The twelve visual regression scenarios stay at a mean difference of
    0.00; every one of the 86 Render Fidelity scenarios
    renders byte for byte the same PNG with `main` and C23 (SwiftShader, `tools/fidelity/render.mjs` driven for both builds
    into separate directories; 80 matched in the parallel run, the 5 that timed out under load and one capture that did
    not reproduce, BarramundiFish, matched when rendered again one at a time), so every figure in
    [FIDELITY-RESULTS.md](FIDELITY-RESULTS.md) stands.
  - Evidence: `RenderQualityTests` (desktop and mobile decisions, the f16 feature, overrides, ranges, header words 21, 22,
    43 and 44 from the quality), `RenderScaleTests` (steps down to the size that holds the target and stays, steps back up,
    undoes a step that did not help, whole steps only, no allocation), `NativeQualityTests` (f16 against f32 on lavapipe,
    a half-size render scaled up to the output and exact again at full size, no diagnostics), `OcclusionPassTests`,
    `WgslSourceTests` (the f16 scene module), the worker options JSON and adapter facts, `PacketGoldenTests` regenerated (all 69 packets 8 bytes longer: header words
    43 and 44, zero; nothing else changed), `GpuTimingTests` and `ShaderFeatureTests` (45 header words). Unit tier 951
    passed in Debug and Release (`FrameAllocationTests` included); Gpu and Samples 102 passed, 9 skipped (8 Blender and the
    RenderDoc test) in Debug and Release on lavapipe, with the DamagedHelmet parity test.
  - Limitations: dynamic resolution follows the frame time only (timestamp queries arrive late and only with
    `GpuTiming`), so a CPU-bound frame is caught only by the undo rule; the output pass runs at the canvas resolution;
    the native renderer renders at the size it is given (`NativeRenderer.RenderScale` is a test hook). The worker host
    decides quality the same way but was not run on the phone. Frame captures do not record the f16 module (replays use
    f32). The device class still comes from the adapter name.
- [x] C24. The canvas follows dynamic resolution (2026-11-30). Same phone and method as C21 to C23 (Galaxy A51, Mali-G72
  MP3 "arm bifrost", Chrome 158, CDP over `adb`, full-screen canvas 411x650 CSS pixels, pixel ratio cap 2). C23 left the
  output pass at the canvas resolution: at a render scale of 50% it was the largest single cost (helmet 8.5 ms of 31.6).
  - Design. `RenderScale` keeps its controller (the scale `e` against the canvas at its full pixel ratio, whole steps,
    the same hysteresis) and now splits `e` between the canvas backing store and the render targets. Once a scale below
    the canvas has held for `RenderScale.CanvasSettle` (90) frames, C# asks for a canvas at that fraction of the full
    ratio (`CanvasRequest`, new header word 45 in thousandths, 0 for the full ratio; `HeaderWords` 46); a step up beyond
    the canvas raises it on the next frame. The executor's `resize()` applies the request, never below
    `DynamicResolution.MinPixelRatio` (default 1 CSS pixel per device pixel; sent at creation as `minPixelRatio`, 0
    without dynamic resolution, so the desktop sizes its canvas as before) and reports the scale it applied with every
    frame (a new last argument of `FrameExports.Frame`, `Callbacks.OnFrame` and `WorkerExports.Frame`). The render
    targets take the rest (`e / applied`), so a clamped request still reaches the scale. Requests are whole steps of the
    scale, so the canvas only takes a few sizes, and a new canvas size restarts the frame-time measurement. The CSS size
    does not change: the compositor scales the canvas up; pointer input, picking (normalised by the CSS rectangle) and
    annotations (placed in CSS pixels) are unaffected, and the overlay stays HTML. Reported in `WebGpuStats.PixelRatio`
    (from the executor), `CanvasScale` and `RenderScale` (now the targets against the canvas as it is; the scene against
    the full canvas is their product), `WebGpuRenderer.CanvasScale`, the overlay's "Quality" row (`canvas ratio r (n%)`),
    `RenderQuality.Summary` (`canvas ratio down to 1`) and the viewer status line (`canvas ratio r`). Viewer: `minratio=`
    (a value at or above the canvas's ratio keeps the C23 behaviour).
  - Worker host: the executor owns the `OffscreenCanvas` backing size (the host reports CSS size and ratio through
    `ResizeAsync`/`resize(width, height, ratio)`), so it gets the same behaviour from the same `resize()`; the host's
    `OnFrame` shim forwards the applied scale. Not run on the phone (the viewer's worker option is checkpoint 4 of
    [PLAN-WORKER-HOSTING.md](PLAN-WORKER-HOSTING.md)). Native: not applicable; a window or an offscreen target is sized by
    its host, and `PacketLayout` reads word 45 without acting on it.
  - Phone, the same build interleaved: C23 behaviour (`minratio=9`) against C24 defaults, steady samples 16 to 30 s after
    the first frame, GPU ms per frame and fps:

    | Scene | C23 behaviour (render 50%, canvas 822x1300) | C24 (canvas 411x650 at ratio 1, render 100% of it) |
    |---|---|---|
    | DamagedHelmet | 30.6 to 32.1 ms (output 8.45 to 8.65), 29 to 31 fps (one 22) | 23.3 to 25.6 ms (output 2.42 to 2.69), 38 to 40 fps |
    | forest, 20 trees | 26.2 to 27.1 ms (output 8.39 to 8.65), 34 to 36 fps | 15.9 to 20.3 ms (output 2.36 to 3.41), 48 to 49 fps (one 35) |
    | lights (8 lights, local shadows) | 72.9 to 81.4 ms (output 8.59 to 8.98), 12 to 13 fps | 66.6 to 71.1 ms (output 2.36 to 2.95), 14 to 15 fps |

    The other passes are unchanged (they already ran at the render size). Stability, helmet, status line every 2 s for 90 s:
    100% to 50% within 10 s of the first frame (88%, 63%, 50%), the canvas moved to 411x650 two seconds later and never
    changed again (one resize in the run); then 37 to 40 fps for 80 s with a single 28 fps sample, against C23's 28 to 30.
    The faster frames do not step the scale back up: the predicted time at the next step (25 ms x (0.625/0.5)^2 = 39 ms)
    is above the target.
  - Sharpness: phone screenshots (`Page.captureScreenshot`, the compositor's output at 1080x1706 device pixels) of the
    helmet with a fixed camera (`still=1&radius=2.2&azim=30&elev=10`) after 30 s: full resolution (`dynres=0`), C23 (render
    50%, `fsOutputScaled`) and C24 (canvas at ratio 1, compositor upscale). Mean gradient magnitude 4.33, 3.21 and 3.33;
    mean absolute difference from full resolution 3.78 (C23) and 3.37 (C24), 1.08 between C23 and C24. A zoomed crop of
    the visor shows the same detail in both reduced modes and slightly crisper thin lines with C24: the compositor's
    bilinear upscale of the tone-mapped image is as sharp as the output pass's bilinear upscale of the HDR scene.
  - Desktop: unchanged by default (no dynamic resolution, so no request and `minPixelRatio` 0). The twelve visual
    regression scenarios stay at a mean difference of 0.00 (they also resize every scenario and fail on validation
    warnings). `tools/bench/gpu-bench.mjs --gpu real --uncapped` on the AMD RDNA 2 integrated GPU at 1280x720: DamagedHelmet
    124 fps (output 0.65 ms), forest 99, lake 113, night 49, 104 lights 80, 260 lights 53, live 124, picking unchanged;
    within C23's figures and run-to-run noise. Render Fidelity: DamagedHelmet, MetalRoughSpheres, TransmissionTest,
    ClearCoatCarPaint and SheenChair render byte for byte the same PNG with `main` (`00af5f6`) and C24 (SwiftShader,
    `tools/fidelity/render.mjs` driven for both builds into separate directories), so every figure in
    [FIDELITY-RESULTS.md](FIDELITY-RESULTS.md) stands.
  - Evidence: `CanvasScaleTests` (a held scale moves to the canvas and the targets return to the canvas size, the canvas
    waits until the scale has held, a floor keeps the rest on the render targets, a step up raises the canvas at once, a
    steady scene resizes once, no request without dynamic resolution, no allocation), `RenderScaleTests` unchanged,
    `RenderQualityTests` (word 45 in thousandths, `minPixelRatio` in the worker options, the summary), `PacketGoldenTests`
    regenerated (all 69 packets 4 bytes longer: header word 45, zero; nothing else changed), `GpuTimingTests` and
    `ShaderFeatureTests` (46 header words). Unit tier 977 passed in Debug and Release (`FrameAllocationTests` included);
    Gpu tier 53 passed, 8 skipped (Blender and RenderDoc) in Debug and Release; with the models the DamagedHelmet parity
    test passed too. The Samples tests skipped here without the downloaded samples (the CI `samples` job runs them;
    nothing they read changed).
  - Limitations: the canvas follows the scale only after it held for 90 frames, so a scene that keeps changing cost stays
    on the render targets; every step up past the canvas resizes it (bounded by the controller's two-second up rule). A
    page that gives the canvas no CSS size would see its layout follow the backing store (true before C24 for any pixel
    ratio). The worker path was not measured on the phone, and the native renderer keeps the size it is given.
- [x] C25. Local lights on mobile: shadow map caching, a mobile local-shadow profile, a per-pixel light limit and a
  dynamic-resolution floor below 50% (2026-11-30). Same phone and method as C21 to C24 (Galaxy A51, Mali-G72 MP3 "arm
  bifrost", Chrome 158, CDP over `adb`). The lights demo (`demo=lights&count=8`: 9 moving point lights and 4 spots with
  overlapping ranges) ran at 14 to 15 fps even at 50%: 16 shadow-map passes per frame (4 spot, 2 points x 6 faces), 16-tap
  Poisson lookups per shadowed light and up to eight lights shaded per pixel.
  - Shadow map caching (`ShadowCache`, C#). Each layer (cascade, spot slot, point-light face) keeps the signature of the
    pass that last drew it: the light projection's bits and, per shadow draw, pipeline, mesh, material and the object slots
    of its instances. A pass runs again only when the signature differs or one of its casters changed this frame: its object
    entry changed (moved, new instance transform, new slot), it is skinned or morphed and any joint or morph weight changed,
    or it sways in a wind that blows (or blew last frame). A structure or material change (`Sync`), a full packet (lost
    executor state, a capture start) and a shadow array allocated again forget every layer; both executors now ask for a
    full packet after a failed frame. A reused pass keeps its matrix (the globals and the tint passes use it) but sends no
    draws and is left out of the pass graph, so the executors need no new code; transmissive tint layers always run.
    `ShadowSlots` keeps a light chosen again in its previous layer, so a camera that reorders the budget's scores does not
    swap layers. `SceneLighting.ShadowMapCaching` (default on) turns it off. Reported as `ShadowPassCounts` in
    `WebGpuStats.ShadowPasses` and `NativeRenderer.ShadowPasses`, the `graphics.shadow.passes` counter (`cached` true or
    false), a "Shadow maps" overlay row and the viewer status line (`shadow maps n drawn, m cached`).
  - Mobile local-shadow profile. `RenderQuality` gains `MaxSpotShadows`, `MaxPointShadows`, `MaxSpotShadowMapSize`,
    `MaxPointShadowMapSize` and `LocalShadowTaps`; `MobileQuality` sets 2 spot and 1 point shadows, 512 and 256 texels and 4
    taps (desktop: the lighting's values, 16 taps). `LocalShadowBudget` is the one place the frame reads budgets and sizes,
    so `SceneLighting`'s own smaller values still win. The tap count is a compile-time choice of the scene module made in C#
    at creation (`WebGpuViewOptions.LocalShadowTaps`, `NativeRendererOptions.LocalShadowTaps`, `WgslSources`): the 4-tap
    filter is a rotated grid of bilinear comparisons written out without a loop or private array, f32, no `discard`. `Common`
    is composed from parts, never by string matching; every exported module with 16 taps is byte for byte the C24 text.
  - Per-pixel light limit. `LightClusters.Build` keeps, in a cluster touched by more than N point and spot lights, the N with
    the highest estimated radiance at the cluster (`LightClusters.Significance`: peak intensity over the squared distance to
    the box centre, floored at half its diagonal, the glTF range window at the nearest point and the spot cone towards the
    centre), lists them in light order and packs the lists again; the shader is unchanged. `SceneLighting.MaxLightsPerPixel`
    (0, no limit) and `RenderQuality.MaxLightsPerPixel` (mobile 8, desktop 0); the smaller set value wins. The first score
    (peak over the distance to the nearest point of the box) let small lights inside a cluster outrank the spots: phone
    captures with 4 per pixel had visible cluster edges (mean 2.65 levels, 4.4% of the pixels off by more than 24). With the
    final score: 4 per pixel 1.40 and 2.4%, 6 per pixel 0.61 and 1.1% (both still with visible edges on columns lit by
    several coloured lights), 8 per pixel 0.03 and 0.01%. Opaque pass at 411x650: no limit 17.7 ms, 8 per pixel 16.0 to 16.3,
    4 per pixel 12.4 to 12.5. The mobile default is therefore 8; 4 is an option for scenes that accept the seams.
  - Dynamic-resolution floor. `DynamicResolution.MinScale` already accepted values down to 0.1; its documentation now states
    the trade-off (pixel cost follows the square of the scale, but below the canvas floor the output pass scales the scene up
    bilinearly, so edges and thin features blur and shimmer, and fixed costs do not shrink). Viewer `minscale=`. With the
    other changes the lights demo holds 34 to 35 fps at 50%, so the mobile default stays 0.5. `demo=lights&count=64` at the
    0.5 floor ran at 28 to 29 fps (GPU 34 to 35 ms, opaque 22); with `minscale=0.25` the scale settled at 25% (canvas 411x650,
    render targets at half of it) and 51 fps (GPU 16.5 ms), visibly softer.
  - Phone, `main` (`a62ee4a`, C24) against C25 (`1922fac`) interleaved, GPU ms per frame and fps (status line samples, a
    warm phone):

    | Scene | C24 | C25 |
    |---|---|---|
    | lights, 411x650 fixed (`dynres=0&dpr=1`) | 42.6 to 42.9 ms (spot shadow 7.0 x4, point 2.3 x12, opaque 26.3 to 26.9), 23 fps | 27.8 to 28.3 ms (spot shadow 4.6 to 5.1 x2, point 0.6 to 0.7 x6, opaque 15.8 to 16.1), 35 fps |
    | lights `still=1`, 411x650 fixed | 42.1 to 43.5 ms, 22 to 23 fps | 26.6 to 27.1 ms (shadow maps 0 drawn, 8 cached; opaque 16.7 to 20.1), 35 to 36 fps |
    | lights, 822x1300 fixed (`dynres=0`) | 109 to 122 ms (opaque 78 to 81), 8 to 9 fps | 81 to 90 ms (opaque 53 to 56), 11 fps |
    | lights, defaults (dynamic resolution, 25 to 50 s after load) | 22 to 24 fps at 411x650; 13 to 14 fps in a run that stalled at 617x975 | 34 to 35 fps at 411x650 (38 to 41 with 4 lights per pixel); 18 to 19 fps in a run that stalled at 617x975 |
    | DamagedHelmet, 411x650 fixed | 25.0 to 25.8 ms (cascade shadow 5.6 to 6.4 x2, opaque 12.2 to 12.7), 37 to 38 fps | 23.2 to 25.8 ms (no cascade pass, opaque 15.3 to 17.2), 40 to 41 fps |
    | forest, 20 trees, 411x650 fixed | 19.6 to 19.7 ms, 48 to 49 fps | 18.6 to 19.0 ms (cascades cached), 50 to 51 fps |

    Attribution on the lights demo at 411x650 (C25 build, options switched back one at a time while the profile defaulted to
    4 lights per pixel): 16 taps instead of 4 cost 5 ms of opaque (17.2 to 17.6 against 12.4, 33 against 40 fps); the C24
    budgets, sizes and filter with caching on gave 37.9 to 39.1 ms and 25 fps with `still=1`, and 42.7 to 43.3 ms and 22 to
    23 fps with `shadowcache=0`. On this tiler the timestamps of the shadow passes overlap the opaque pass: with the mobile
    profile, caching the eight remaining passes of the still demo moved the GPU frame by about 0.5 ms (27.3 to 27.8 ms with
    `shadowcache=0`) and the helmet's cached cascades did not change its GPU frame (25.1 to 26.2 ms uncached); the passes
    that are not run are visible in the frame rate only where they were a larger share (C24 budgets: 22 to 25 fps).
  - Image check on the phone (`Page.captureScreenshot`, 1080x2186, fixed camera, `still=1`, `dynres=0&dpr=1`): DamagedHelmet
    (`radius=2.2&azim=30&elev=10`) and the forest (`wind=0`) are byte for byte the same with C24 and C25; the C25 build with
    the C24 budgets, sizes, 16 taps and no light limit is byte for byte C24 (caching changes nothing on the device); 4 taps
    against 16 differ by a mean of 0.013 levels (at most 20); the lights demo with the C25 defaults differs from C24 by 0.42
    levels (0.80% of the pixels by more than 24), from the lights that no longer cast shadows within the smaller budgets.
  - Desktop: unchanged by default (desktop class, the lighting's budgets and sizes, 16 taps, no light limit; caching gives
    identical images). Visual regression twelve of twelve at a mean difference of 0.00 after each change. Render Fidelity:
    DamagedHelmet and LightsPunctualLamp render byte for byte the same PNG with C24 and C25 (SwiftShader,
    `tools/fidelity/render.mjs`; SheenChair failed to render in both builds, a harness emulation error), and every exported
    WGSL module is byte for byte the C24 text. `tools/bench/gpu-bench.mjs --gpu real --uncapped` on the AMD RDNA 2 integrated
    GPU at 1280x720, two runs of each build (machine load 13 to 21): GPU ms per frame C24 against C25, forest 8.6 to 8.8
    against 8.0 to 8.1, lake 7.0 to 7.5 against 6.4 to 6.9, night 16.4 to 16.8 against 16.2 to 16.5, 104 lights 10.1 to 10.3
    against 10.1 to 10.4, 260 lights 15.0 to 15.1 against 15.3 to 15.8, live 6.3 to 6.6 against 5.4 to 5.5, DamagedHelmet
    6.6 against 5.6 to 5.9 (the cached cascades); frame rates within the run-to-run noise of the loaded machine (helmet 118
    to 119 against 126 to 139, 104 lights 68 to 75 against 61 to 68), picking unchanged. The forest bench's "with wind"
    scenario has no wind (`Wind.Speed` defaults to 0): its cascades are cached; with `wind=5` they are drawn every frame.
  - Evidence: `ShadowCacheTests` (a static scene draws its maps once, then none; a moving caster or light redraws only the
    layers that see it; a full packet, a reassigned material, a new array and the switch redraw everything; swaying casters
    redraw while the wind blows and once after; a light chosen again keeps its layer; cached and redrawn frames allocate
    nothing), `NativeShadowCacheTests` (a nine-frame sequence of static frames, a moving crate, spot light, lantern and camera
    is byte for byte the uncached image on RADV, with 0 passes drawn on static frames and 1 for the moved spot),
    `LocalShadowProfileTests`, `WgslSourceTests` (the 4-tap modules), `NativeQualityTests` (4 taps against 16),
    `LightLimitTests`, `NativeLightLimitTests` (a limit no cluster reaches draws the same bytes; 4 per pixel within 0.5
    levels of every light), `CanvasScaleTests` (a 0.25 floor goes past the canvas floor onto the render targets),
    `FrameBenchmarkTests` (a quiet forest frame sends no shadow draws: 8 KiB instead of 19), `NativeTimingTests` (caching
    off, so every pass kind runs). `PacketGoldenTests` regenerated once, for caching (14 of 69 frames: passes reused); the
    profile and the light limit leave the desktop packets unchanged. Unit tier 1016 passed in Debug and Release
    (`FrameAllocationTests` included); Gpu tier 57 passed, 7 skipped (Blender and RenderDoc) in Debug and Release, with the
    DamagedHelmet parity test.
  - Limitations: caching is conservative: any change to a caster's object entry, any joint or morph change of any skinned or
    morphed node, and any wind redraw every layer such a caster is in, and the cascades follow the camera, so an orbiting
    camera redraws them every frame. A cluster seam remains possible where more than eight comparable lights overlap on
    mobile. Frame captures do not record the 4-tap module (replays use 16 taps). The dynamic-resolution controller sometimes
    stays above the floor for a while after a step it judged useless (the 600-frame undo block; seen with both builds),
    which makes default-option frame rates noisy; the fixed-resolution rows above are the comparison. The worker host gets the
    same options and modules but was not run on the phone.
- [x] C26. Frame captures record the shader module variant; dynamic resolution no longer sticks after a step it judged
  useless (2026-12-01). The two open items of C25. Same phone and method as C21 to C25 (Galaxy A51, Mali-G72 MP3 "arm
  bifrost", Chrome 158, CDP over `adb`).
  - Captures. `FrameCapture.FormatVersion` 3 writes, after the cascade shadow map size, the local-shadow filter taps (int32,
    16 or 4) and a byte for the half-precision scene module: the WGSL choices a renderer makes at creation besides the
    sample count, which was already recorded (`WgslSources.Get` takes nothing else). `FrameCapture.LocalShadowTaps`,
    `HalfPrecision` and `Version`; `ToString` names them. Version 2 files still load (`MinFormatVersion` 2) as 16 taps in
    full precision, the modules every version-2 recorder used unless it ran the mobile profile or f16; bad tap counts or
    flags are a corrupt file. Both recorders pass what they compiled (`WebGpuViewOptions` as applied by
    `RenderQualityDecision`, so f16 only when the adapter had `shader-f16`; `NativeRenderer.HalfPrecision`).
    `NativeRenderer.Replay` resolves the modules from the capture (WGSL overrides of the replaying renderer still apply); a
    half-precision capture on a renderer without f16 replays in full precision with a warning (`Other`, detail
    `shader-f16`). `sufficit-graphics replay` creates its renderer with the capture's taps and precision. No executor or
    packet change.
  - Dynamic resolution, root cause. `RenderScale` judged a step down by an exponential average (weight 0.1) seeded with the
    first frame measured after the change: that frame kept 0.9^19 = 13.5% of the weight at the decision, so one stalled
    frame there (render targets reallocated, a pipeline compiled on first use, a canvas reconfigured, frames in flight)
    added a seventh of the stall to the "after" time. A 100 ms stall made the useful step 1 to 0.875 look useless: it was
    undone, the scale was held for 600 frames (40 s at 15 fps), and every retry met the same stall, so in a synthetic model
    (`FrameTimeModel`: 9 ms fixed, 72 ms scene and 10 ms output at the full canvas, the canvas floor at half the ratio) C25
    stayed at 1 for the whole run instead of reaching 0.5 at frame 96. On the phone the same pattern held the lights demo at
    0.875 or 0.75 for 28 to 80 s.
  - Fix. Decisions read the mean of the last frame times without the fastest and slowest tenth (`RenderScale.FrameWindow`, a
    preallocated ring, insertion sort, no allocation): a step down and its judgement read the last 20, a step up the last
    60; the time to beat is the larger of the 20-frame and newest-10-frame means, so a step taken while frames are getting
    slower is not judged against older, faster frames. An undone step holds the scale for a back-off measured in frame time
    (`BlockMs` 4 s, doubled for each further useless try from the same scale, at most `MaxBlockMs` 32 s), and the hold is
    lifted at once when frames at the kept scale become 15% slower than when it was set (the scene changed). A first
    version used the median: on the phone the helmet then stepped up from 0.5 into 32 ms frames (30 fps instead of 40),
    because a GPU-bound browser presents at whole display intervals (a 24 ms frame alternates 16.7 and 33.3 ms) and the
    median of such intervals can be the short one; `FrameTimeModel.VsyncMs` reproduces it, and the trimmed mean over 60
    frames holds 0.5.
  - Tests. `RenderScaleConvergenceTests` (deterministic noise): a 100 to 250 ms stall on frame 1, 5 or 6 after each resize
    still reaches 0.5 by frame 96 (C25: stuck at 1 with the stall on frame 5); display-quantized frames hold 0.5 for 5400 frames
    (five seeds); a pixel-bound device (70 ms at the full canvas) converges to 0.625 from above and from below; no
    oscillation in 16000 noisy frames (noise 15% and 25%, the converged device and one sitting 1.6% under the step-down
    threshold: at most one further step, never back); a 2 s spike of 40 ms per frame steps down and returns to 0.625 within
    120 frames with no hold left; a CPU-bound device (60 ms at any scale) retries after 4, 8, 16, 32 and 32 s; a heavier
    scene lifts a 32 s hold and steps down 5 frames later; stalls, spikes and holds allocate nothing (the controller's allocation tests
    now take the least of three runs, as `FrameAllocationTests`: the first CI run of C26 saw 3680 bytes once in
    `CanvasChangesAllocateNothing` under coverage on Linux Debug, not reproducible locally in 1045-test runs). `RenderScaleTests`
    (the existing undo test now spans the first back-off), `CanvasScaleTests` unchanged and green.
    `FrameCaptureTests` (the variant round-trips, a rewritten version-2 file loads with 16 taps and f32 and replays record
    for record, bad fields and older versions are rejected), `NativeFrameCaptureTests` on RADV (a capture of the 4-tap
    profile replays byte for byte on a renderer created with 16 taps, while the same file rewritten as version 2 differs;
    an f16 capture replays byte for byte on an f16 renderer and within 0.5 levels with a warning on an f32 one).
  - Phone, `main` (`6ad7b97`, C25) against C26 interleaved, defaults (`dynres` on), status line every 2 s for 90 s after the
    first frame, four rounds:

    | Scene | `main` | C26 |
    |---|---|---|
    | lights (`demo=lights&count=8`) | settled at 411x650 after 10, 44, 55 and over 91 s: held at 0.875 (canvas 719x1138, 14 to 15 fps) for 36 s and 80 s, and at 0.75 (617x975) for 28 s | settled at 411x650 after 10 to 14 s in all four rounds, then 34 to 35 fps (median; one sample of 22) |
    | DamagedHelmet | settled at 411x650 after 12 to 14 s, 40 to 41 fps | final build: 411x650 after 12 to 14 s, 39 to 40 fps; the median build of round 1 stepped up to 514x813 (30 to 32 fps), the reason for the trimmed mean |

  - Desktop: unchanged (no dynamic resolution, and captures only gained header fields). Visual regression twelve of twelve
    at a mean difference of 0.00; `PacketGoldenTests` unchanged (no packet change). Unit tier 1045 passed in Debug and
    Release (`FrameAllocationTests`, `TestCategoryTests` and `SourceLayoutTests` included); Gpu tier 58 passed and 8 skipped
    (samples and models not downloaded here, RenderDoc) in Debug and Release on RADV.
  - Limitations: the controller still predicts a step up as if the whole frame scaled with pixels, so from below it can
    stop one step under the scale it reached from above when fixed costs are large (the 15% band is deliberate). Captures
    record only module choices made at creation; a capture taken after `ReloadShadersAsync` replays with the built-in
    sources. The worker host was not run on the phone.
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
    [PLAN-WORKER-HOSTING.md](PLAN-WORKER-HOSTING.md); done 2026-12-02: `demo=crowd&names=1&worker=1` places every label).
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
- [x] C32. Shadow cost with animated casters (2026-12-01). Shadow map caching (C25) stops helping when a caster, the camera
  or the sun moves every frame. Same phone and method as C28 (Galaxy A51, Mali-G72 MP3, Chrome, CDP over `adb`, 411x650
  fixed with `dynres=0&dpr=1`, AOT publish, ten status samples a second apart per variant, variants interleaved, the phone
  hot and steady: output pass 2.4 to 2.7 ms); desktop AMD RDNA 2 integrated at 1280x720, headless Chrome uncapped, 24 to 30
  status samples per variant (a single sample no longer means anything once cascades take turns).
  - What the phone's numbers meant. C27 to C29 read "cascade shadow 15 ms x2" for the 500-character crowd and blamed the
    cascades. With `shadows=0` the same frame costs 39.0 ms against 43.4 ms, and the missing 20 ms reappear in the opaque
    pass (31.9 ms instead of 12.2): on this tiler the first pass of a frame carries the frame's vertex and binning work in
    its timestamp. What every cascade pass together really costs there, by switching shadows off: crowd of 500 seen from
    afar 4.3 of 43.4 ms; the same crowd from inside (`radius=14`, full meshes within 30 m) about 34 of 72 ms; meadow of
    50,000 clumps in the wind 1.0 of 19.6 ms; the forest under a sun moving 3 degrees a second 3.0 of 21.5 ms (its frame
    rate, 34 to 38 against 45 to 46 with a still sun, is lost to the sky generation in C# and the environment prefilter,
    not to the cascades). So on the phone only the near crowd had much to gain; the desktop, where passes are timed one by
    one, shows the rest.
  - Five changes, all in C#, no executor, packet or WGSL change (`PacketGoldenTests` unchanged):
    1. Far cascades take turns: `ShadowCascadeInterval` n (`WebGpuViewOptions`, default 1; `MobileQuality`, default 2;
       `NativeRendererOptions`, default 1; `RenderQuality`). While what it shows keeps changing, cascade 1 is redrawn every
       n frames, cascade 2 every 2n, cascade 3 every 4n (at most every 8), layer c when frame + c is a multiple of its
       interval, so two far cascades never share a frame. `ShadowCache.Resolve` answers `Draw`, `Same` or `Stale`; a stale
       cascade sends no draws and the frame (globals, pass matrix, tint layer) uses the projection and texel size the layer
       was drawn with (`ShadowCache.Drawn`). It then owes a redraw, which it gets on its next turn even if everything has
       stopped. A cascade that waits is fitted 12.5% larger (`CascadeShadows.Margin`), and one whose stored projection no
       longer covers the view slice's bounding sphere (`ShadowCache.Covers`: a camera cut, a fast turn) is redrawn at once.
       The first cascade, with the shadows next to the camera, is never deferred: no popping near the viewer.
    2. The cascades follow the light in steps: `ShadowLightStep` degrees (browser 0.05, mobile 0.1, native 0 so an
       offscreen render never depends on earlier frames). `CascadeShadows.Hold` keeps the direction the cascades were
       fitted to until the light has turned past the step (measured by the sine of the angle: a dot product cannot resolve
       hundredths of a degree in single precision); shading always uses the light's own direction, and a still light gives
       the exact image. At 0.05 degrees the shadow of a 10 m mast moves under 2 cm per step at 45 degrees of elevation.
    3. A limit for animated casters: `DynamicShadowDistance` metres (desktop 0, mobile 30). Skinned, morphed and
       wind-swayed casters whose bounds are centred farther than that from the camera are left out of every shadow pass
       (`DrawBatcher.LimitAnimatedCasters`; for GPU-culled sets that sway, the reach of their shadow list). Static casters
       are not limited: their maps are cached.
    4. `NodeInstances.ShadowDistance` (scene content): instances farther than that cast no shadow, on the CPU path
       (`DrawItem.ShadowFar`) and on the GPU path (the set entry's shadow reach, the smaller of the lighting's, the node's
       and the animated limit).
    5. `Node.ShadowMesh` (scene content; `SkinnedCrowd.ShadowMesh`): a simpler mesh casts the node's shadows, primitive k
       standing for primitive k of the mesh (a missing one casts nothing; morphed and alpha-masked primitives keep their
       own geometry). Only the mesh id of the shadow draws changes (`GpuResources.ShadowMeshId`, `DrawItem.ShadowMesh`);
       slots, palettes and the main draws stay. The crowd demo casts with its 538-vertex level instead of the 2,151-vertex
       one (`shadowlod=0` turns that off).
    Not done, with the reason: a static/dynamic split of the depth maps (a second array and a per-frame copy per layer, new
    code in three executors, and on a tiler the copy is a full pass: not among the cheapest); per-cascade caster culling by
    projected size (a 1.8 m character or a 0.4 m grass clump is 4 texels or more in the mobile far cascade, so nothing in
    these scenes would be dropped); per-cascade lists for GPU-culled sets (more regions and executor code; the shadow
    reach above gives most of it).
  - Desktop, GPU ms per frame (mean) and frames per second, `main` behaviour (`cascadeinterval=1&lightstep=0&dynshadow=0`,
    `shadowlod=0`) against each knob:

    | Scene | Before | With | What it buys |
    |---|---|---|---|
    | crowd of 500 from afar (every character already on the simple mesh) | 7.37 ms, cascades 1.00 ms, 121 to 126 fps | defaults: 7.34 ms; `cascadeinterval=2`: 6.92 ms, cascades 0.50 ms, 129 to 137 fps | nothing by default; 0.45 ms opt-in |
    | crowd of 500 from inside (`radius=14`) | 13.53 ms, cascades 4.54 ms, 55 to 66 fps | defaults (shadow mesh): 11.02 ms, cascades 1.92 ms, 64 to 84 fps; with `cascadeinterval=2`: 9.88 ms, cascades 0.63 ms, 72 to 95 fps | 2.5 ms by default, 3.6 ms with turns |
    | meadow, 1M clumps, `wind=5` | 23.22 ms, cascades 7.52 ms, 38 to 43 fps | defaults: unchanged; `cascadeinterval=2`: 20.28 ms, cascades 4.84 ms, 46 to 49 fps; `cascadeinterval=4`: 19.45 ms, 48 to 50 fps; `grassshadow=25`: 18.1 ms, cascades 2.6 ms, 54 fps; `dynshadow=30`: 18.2 ms, 50 fps; `cascadeinterval=2&dynshadow=30`: 16.4 ms, 52 fps (the last three single samples) | nothing by default; up to 6.8 ms opt-in |
    | forest of 2,000, `sky=9&daycycle=120` (3 degrees a second) | 9.47 ms, cascades 0.80 ms, 3.0 maps drawn per frame | default step 0.05: 9.42 ms, cascades 0.44 ms, 1.1 maps per frame; 0.1: 8.81 ms, 0.3 maps; 0.25: 8.57 ms, 0.2 maps (still sun: 8.45 ms) | 0.4 ms by default in this time-lapse; at a game's 0.25 degrees a second the cascades are redrawn 5 times a second instead of every frame |

    Desktop defaults stay conservative: turns and the animated limit are off, the light step is too small to see, and the
    crowd's shadow mesh is the demo's choice. Frame rates there are bounded by C# in these scenes (the non-AOT build:
    C# 3 to 9 ms), so the GPU column is the measure.
  - Phone, GPU ms per frame (mean of ten samples) and frames per second, before against the mobile defaults (turns every 2
    frames, step 0.1, animated casters within 30 m, the crowd's shadow mesh), two rounds:

    | Scene | Before | After | Shadows off (the bound) |
    |---|---|---|---|
    | `demo=crowd&count=500` | 44.6 to 44.8 ms, 18 to 22 fps | 39.6 and 41.9 ms (38.7 without one stalled sample), 18 to 26 fps | 39.0 ms, 22 to 26 fps |
    | `demo=crowd&count=500&radius=14` | 71.7 ms (78.4 in the diagnostic round), 12 to 14 fps | 43.1 ms, 17 to 24 fps | about 38 ms, up to 27 fps |
    | `demo=meadow&count=50000&wind=5` | 19.6 to 19.9 ms, 46 to 49 fps | 19.1 to 19.5 ms, 47 to 49 fps | 18.6 ms, 49 to 51 fps |
    | `demo=forest&count=20&sky=9&daycycle=120` | 21.5 to 22.6 ms, 31 to 39 fps | 20.4 to 20.9 ms, 32 to 39 fps (0.7 to 0.9 maps drawn per frame instead of 2) | 18.5 ms, 36 to 44 fps |

    One knob at a time on the far crowd (before 44.6 to 51.2 ms in that round): the shadow mesh alone 46.3 ms (every
    character is past 30 m there and already on the simple mesh), turns alone 43.2 ms, the animated limit alone 38.7 ms
    and 24 to 26 fps (every character is past 30 m: the whole of what shadows cost in that view). From inside the crowd the
    shadow mesh is the gain: 78.4 ms without it, 46.1 ms with it and nothing else. The frame rate of the far crowd is
    bounded by the main pass (500 skinned characters) and by C# (12 to 14 ms per frame), which these changes do not touch.
  - Correctness. `NativeShadowUpdateTests` on RADV: ten frames of a walker next to the camera, columns out to 60 m and an
    orbiting camera with turns every 2 frames differ from the exact renderer by a mean of 0.004 to 0.006 levels with no pixel
    off by more than 24, while 19 passes are drawn instead of 30; a light held 0.3 degrees inside a 0.5 degree step draws no
    pass and differs by 0.05 levels, and past the step the image is byte for byte the exact one; a 12 x 6 sphere casting
    for a 48 x 24 one differs by 0.02 levels. Phone captures of the far crowd, before and after: at 30 m and more the
    characters' shadows are a few pixels and are gone with the animated limit, the one visible difference of the mobile
    defaults; `MobileQuality.DynamicShadowDistance = 0` keeps them for about 5 ms a frame in that view.
  - Evidence: `ShadowUpdateTests` (far cascades take turns over 16 frames with moving casters: 16, 8 and 4 redraws, never
    two far cascades in one frame, each waiting cascade redrawn once after everything stops; a waiting cascade's pass and
    globals matrices are the ones it was drawn with and still cover the slice under an orbiting camera; a camera cut redraws
    at once; `Covers`; the desktop defaults give the packets of no quality at all, byte for byte; the cascades follow a
    turning sun every fourth frame at a 0.05 degree step while the shading direction follows every frame; animated casters
    past the limit and instances past their shadow distance on both paths; swaying grass limited only while the wind blows;
    zero allocations; the decision per device class, clamps and intervals per cascade), `ShadowMeshTests` (shadow draws name
    the proxy and main draws do not, a missing proxy primitive casts nothing, assigning and removing a proxy rebuilds the
    draws and releases its mesh, morphed and masked primitives keep their geometry, a crowd casts with its shadow mesh at
    every level, zero allocations), `NativeShadowUpdateTests`. Unit tier 1190 passed in Debug and Release
    (`FrameAllocationTests`, `TestCategoryTests`, `SourceLayoutTests` included); Gpu tier 58 passed and 8 skipped (samples,
    Blender, RenderDoc) in Debug and Release on RADV; visual regression 18 of 18 at a mean difference of 0.00 with the AOT
    build (the `crowd` golden has no differing pixel with the shadow mesh: its characters are past the level distance).
    `tools/bench/gpu-bench.mjs` gained `--query` for A/B runs of viewer options.
  - Limitations: a waiting far cascade shows casters up to 1, 3 or 7 frames late (animation in far shadows at half, a
    quarter or an eighth of the frame rate), and a cascade is still redrawn at once when the camera outruns its margin, so a
    fast camera gains nothing. The light step shows as the far shadows of tall objects moving in steps under a low sun.
    The animated limit removes shadows abruptly at its distance. GPU-culled sets ignore `Node.ShadowMesh`, and every shadow
    pass still draws all of a set's casters within its reach. Skinned casters count as animated even while they stand
    still. On the phone the crowd's remaining cost is its main pass and C#, and the moving sun's is the sky generation.
- [x] C33. Cost of a moving sun on mobile (2026-12-01). C32 left the forest under a sun moving 3 degrees a second at 34 to
  38 fps against 45 to 46 with a still sun on the phone, with shadows off too. Same phone and method as C32 (Galaxy A51,
  Mali-G72 MP3, Chrome 158, CDP over `adb` driving one existing tab, 411x650 fixed with `dynres=0&dpr=1`,
  `demo=forest&count=20&sky=9&daycycle=120`, 15 status samples a second apart after 10 s, builds interleaved, two rounds,
  the phone hot and steady), with a measurement build that also timed every pass of the environment build on the GPU,
  counted the drawn frames' intervals (canvas `getCurrentTexture`) and read the GC counters.
  - Where the cost was. Every new sky map was prefiltered on the GPU in one frame: 130 to 140 ms (equirect 5, specular mips
    5/12/23/33/56 ms: the rough mips multiply their sample count by 64 roughness^4, so the 8x8 roughness-1 mip took 6,144
    samples per texel), about once a second with AOT (C# 67 to 77 ms per map). That gave 16 to 19 frames over 100 ms in 15 s
    and the lost frame rate. The C# generation itself took its budget every frame (2.2 to 2.35 ms with AOT; 3.1 to 3.6 ms
    interpreted, because one unit, a 256-texel map row, took about 3 ms there and overran the 2 ms budget). Each map also
    allocated 0.65 MB (19.3 MB in 15 s and a gen-2 collection with AOT). Interpreted, a map took 0.7 to 0.84 s of C#, so only
    0.13 to 0.26 maps a second reached the GPU, and the hot phone was bound by its 21 ms GPU frame either way (42 to 43 fps
    moving against 44 still; on a cool phone at the start of the session 55.5 against 57.8).
  - `SkyQuality` (`High`, `Medium`, `Low`): `WebGpuViewOptions.SkyQuality` (default `High`), `MobileQuality.SkyQuality`
    (default `Medium`), `NativeRendererOptions.SkyQuality`, `RenderQuality.SkyQuality` (`Summary`: "sky medium"), decided in
    `RenderQualityDecision`; viewer `skyq=`, CLI `--skyq`. `SkyDetail` holds the sizes: `High` is C27 (48x24 table of
    16-step marches, 256x128 map, 128 cube, five mips, 96 samples); `Medium` a 40x16 table of 8 steps, the same map, a 64
    cube with four mips (the roughest still 8x8) and 16 base samples; `Low` 40x12 of 6 steps, a 128x64 map, a 32 cube with
    three mips and 12 samples. The levels were chosen by bisecting native renders against `High` (640x400, sunset towards
    the sun, mean difference and share of pixels off by more than 24): 24 samples alone 0.20; the 64 cube 0.85 (0.13%); a
    128x64 map doubled it (1.54, 1.2%); 32 table rows 1.5% (the horizon needs its rows), 40 rows, 16 columns and 8 steps
    changed nothing visible. The mip count and sample count travel in the existing upload (`EnvironmentUpload.Roughness`,
    `Samples`), so the executors, the packet and the capture format are unchanged.
  - Lossless for every level, so also on the desktop: maps, texels and uploads come from a pool of three
    (`SkyEnvironment.PoolSize`; consecutive maps stay distinct objects, an exact frame can finish two generations at once),
    remembered once by `EnvironmentUpload.Remember` and written again in place, so a moving sun allocates nothing (the
    SH9 band weights were a per-map array in Debug builds); map rows are written in runs of 32 texels and the SH9 rows in
    runs of their own (`SkyEnvironment.RunTexels`), so the budget holds when interpreted; the table cells, columns and the
    SH9 projection's trigonometry are found once per map or per size (`SkyView.Cell`, `SkyEnvironment.Columns`), and half
    floats are written through a `ushort` view. Native renders of noon, sunset, night, dusk and 7.25 h are byte for byte
    those of `59973e7`. Telemetry: `WebGpuStats.SkyFrameMs`/`SceneLighting.SkyFrameMs` (the sky's C# per frame), viewer status
    `sky h, n env, x ms, y ms/frame`; viewer `skyangle=`, `skyinterval=`, `skybudget=` set the update policy.
  - Phone, AOT (the published viewer), frames per second, frames over 100 ms in 15 s, maps per second and GPU per map:

    | Build | fps | > 100 ms | p99 frame | maps/s | GPU per map | C# per map | allocated in 15 s |
    |---|---|---|---|---|---|---|---|
    | `main` (59973e7) | 37.9 to 38.8 | 16 to 19 | 137 to 158 ms | 1.0 to 1.1 | 129 to 138 ms | 67 to 77 ms | 19.3 MB, a gen-2 GC |
    | C33, `skyq=high` | 37.0 to 38.3 | 17 to 19 | 151 to 154 ms | 1.1 to 1.2 | 129 to 141 ms | 55 to 77 ms | 0 |
    | C33, mobile default (`Medium`) | 41.7 to 43.5 | 0 to 2 | 69 to 70 ms | 1.7 to 1.8 | 23 to 34 ms | 29 to 56 ms | 0 |
    | C33, `Medium`, `shadows=0` | 47.4 to 48.2 | 0 | 57 ms | 1.8 | 23 to 28 ms | 50 to 57 ms | 0 |
    | still sun | 45.5 to 45.7 | 0 | 50 to 53 ms | 0 | | | 0 |

    The remaining 2 to 4 fps against a still sun are the cascades redrawn for the moving light (shadows off gives 47 to 48)
    and the sky's 2 ms of C# per frame. With maps coming faster the lighting lags less: 1.7 maps a second at 3 degrees a
    second is under 2 degrees behind (it was about 3).
  - Phone, interpreted (the default viewer build): `main` 42.3 to 43.4 fps, C33 43.1 to 43.7, still sun 44.1 to 44.5 (the
    hot phone is GPU-bound at 21 ms); GPU per map 129 to 141 ms against 23 to 35; C# per map 0.70 to 0.84 s against 0.49 to
    0.56 s; the sky's C# per frame 3.1 to 3.6 ms against 2.7 to 2.8 (the 2 ms budget plus 0.4 to 0.8 ms of positions, light
    and exposure, which interpreted code pays even for a still sun). Every interpreted run, still sun included, shows one
    frame of about 380 ms in 15 s, unrelated to the sky.
  - Desktop (AMD RDNA 2 integrated, headless Chrome uncapped, 1280x497, forest of 2,000 trees, same time-lapse, AOT, two
    rounds): `main` 116.5 and 117.2 fps, C33 116.0 and 116.4; 1.8 maps a second, 12.2 ms of GPU per map in both; 17.4 MB
    allocated in 12 s with a gen-2 collection against none. `skyq=medium` there: 1.7 ms of GPU per map. C# per map (unit
    benchmark, Release JIT): `High` 6 to 10 ms by day and 16 at night, `Medium` 1.6 to 2.2, `Low` 0.7 to 0.8.
  - Evidence: `SkyQualityTests` (the decision per class and its overrides, the sizes of each level and the roughest mip at
    8x8, uploads of `Medium` and `Low` with their cube, mips and samples and SH9 irradiance within 3.5% of `High` (bound 6%) at noon,
    sunset and night, pooled maps in turn with uploads that follow their texels, a changed level generating again at once,
    the units of a spread `Medium` generation, zero bytes per frame for a moving sun at `High` and `Medium`),
    `SkyTests` (units in runs), `NativeSkyQualityTests` on RADV (192x128, mean difference against `High`: `Medium` noon
    0.36, sunset 0.98 with 0.5% of pixels off by more than 24, night 0.33; `Low` 0.75, 2.59 with 4%, 0.97),
    `PacketGoldenTests` unchanged, the native renders above byte for byte. Unit tier 1208 passed in Debug and Release
    (`FrameAllocationTests`, `TestCategoryTests`, `SourceLayoutTests` included); Gpu tier 59 passed and 8 skipped (samples,
    Blender, RenderDoc) in Debug and Release on RADV; visual regression 18 of 18 at a mean difference of 0.00 (AOT build).
  - Not done, with the reason: spreading the prefilter over frames (state in three executors; at `Medium` a map is 23 to 34
    ms of GPU, about one extra frame, and none exceeded 100 ms); generating the sky on the GPU (a WGSL port of the march and
    the tables, an SH9 reduction read back or kept on the GPU, and the desktop image would change); cross-fading two maps
    (the lag shrank instead). The 64 cube and the coarser table soften the horizon band and the glow around a low sun a
    little (`MobileQuality.SkyQuality = SkyQuality.High` keeps C27's sky).
- [x] C34. Pixel readback, raw images and more mesh primitives (2026-12-02). Ultima's renderer plan (checkpoints 3 to 5) hit
  library gaps and worked around them: parity scenarios could not read the image (software WebGPU frames do not reach
  Playwright screenshots there, and the library had no readback), CPU-generated ground textures were PNG-encoded per chunk
  (`TerrainPng`) because renderers uploaded encoded images only, and the game built its own cylinder (`GraphicsShapes`) and
  drew UV spheres where Babylon.js has icospheres.
  - Readback. `WebGpuRenderer.ReadPixelsAsync(PixelRegion, PixelSource)` reads the next drawn frame: `Output` (RGBA8, the
    final image after bloom, AO, fog, tone mapping and display encoding, at the canvas size) or `LinearScene` (RGBA16F, the
    HDR scene target the output pass reads, at the render size). The JS executor queues the request; the next `execute()`
    records `copyTextureToBuffer` from the canvas texture or the HDR target into that frame's encoder, submits and maps
    the buffer (`copyPixels`, `finishPixels`); frames without a request check one field. The first `Output` request
    reconfigures the canvas with `COPY_SRC` (other apps never pay for the usage); requests move to the new executor on
    device recovery and shader reload, and are rejected on dispose. The reply is a 16-byte header (width, height, bytes per
    row, format: RGBA8, BGRA8 for a canvas in its preferred format, RGBA16F) and the padded rows; `PixelReadback.Unpack`
    (C#, shared) drops the padding and swaps BGRA. Blazor gets the bytes as `byte[]`; the worker host returns the
    `Uint8Array` as a `JSObject` that C# copies once (`copyBytes`), and `PostPixelsAsync(port, tag)` posts the unpacked
    pixels to the page with a transferred buffer. `DownloadPixelsAsync` and the overlay's "Frame PNG" button save a frame.
    Natively, `NativeRenderer.ReadPixels` reads the last frame with the same layout and unpacking; `Render` (and capture
    replay) now go through it, so `Render(w, h).Rgba` and `ReadPixels().Data` are the same bytes. `FramePixels`: `GetPixel`,
    `Average`, `EncodePng`, `ToImage`. CLI `render ... --region x,y,w,h --linear file.png`.
  - Raw images. `Image.FromPixels(w, h, texels, ImagePixelFormat.Rgba8|Rgba16Float|R8)` keeps the texels; C# names the GPU
    format and texel size in the MIME type of `createTexture` (`RawTexels`: `application/x-sufficit-texels;format=
    rgba8unorm-srgb;bpt=4`; sRGB only for RGBA8 in an sRGB slot) and sends the size as the call's width and height, so the
    executor call, the channels and the capture record are unchanged; the executors `writeTexture` and build the mips with
    the existing mipmap pass (any renderable format). `TextureSizeLimit` halves oversized raw images in C# (box filter per
    format) and `TextureFootprint` counts them at their texel size. `SetPixels` (same size, copies into the image's array,
    allocates nothing) or `Pixels` plus `MarkPixelsChanged` bump `Image.Version`; `FrameBuilder.Sync` compares the version
    of each raw texture (`GpuResources.RefreshTexels`, a list of value tuples) and the renderers send the new
    `updateTexture(id, texels, mime, width, height)` (both executors and the worker host: `writeTexture` into the same
    texture and new mips, so material bind groups stay); captures record it as record 11. `Image.EncodePng` writes a file
    (RGBA8 as is, R8 grey, half floats clamped) and `GltfWriter` uses it for raw images. `NormalMaps.FromHeights` and
    `FromHeightImage` build a raw RGBA8 tangent-space normal map from heights in C# (central differences, wrap or clamp).
  - Shapes. `MeshBuilder.Cylinder`, `Cone`, `TaperedCylinder`, `Icosphere` (recursive subdivision, 10·4ⁿ + 2 corners and
    20·4ⁿ triangles, UVs as `Sphere` with seam and pole corners duplicated so no triangle wraps), `Torus`, and
    `Capsule(r, h, MeshPivot)`; `MeshPivot.Center` (default for the new shapes, like Babylon.js) or `Base`. All have caps
    or are closed, counter-clockwise outward triangles, unit normals (slanted sides for cones) and tangents.
  - Not changed: point lights keep the glTF falloff (1/d² with the range window); Babylon.js standard materials fade
    linearly without the 1/π, and [GAME-INTEGRATION.md](examples/GAME-INTEGRATION.md) gives the intensity that matches one
    at a reference distance, with the shapes' Babylon.js equivalents (radius against diameter, icosphere subdivisions).
  - Bug found by the browser test: an executor on an `OffscreenCanvas` read `clientWidth` (undefined) until the host's first
    `ResizeAsync`, so its first frames failed with "Value is not of type 'unsigned long'". It now keeps the canvas's own
    size until the host reports one (JS only; the native executor is sized by its host).
  - Evidence: `MeshShapeTests` (every new shape closed with each edge used once in each direction after welding seams,
    positive volume within 2% of the solid's, unit normals on the side each triangle faces, unit tangents perpendicular
    to them; icosphere counts for 0 to 4 splits, largest triangle at most 2.1 times the smallest, UVs equal to the UV
    sphere's for the same direction and no triangle spanning the seam; cylinder, cone and torus vertex and triangle counts,
    pivots and UV ranges; the centred capsule), `RawImageTests` (validation, `SetPixels` 0 bytes allocated for 10 updates of
    a 64x64 image, PNG of each format, glTF export as PNG, flat and sloped heights to normals),
    `RawTextureTests` (MIME round trip per format, plans and halving for RGBA8 and half floats, memory per format and in the
    estimator, one in-place update per edit and none for an unchanged frame, updates detected with 0 bytes allocated,
    released textures no longer watched, capture records, the inspector's description), `PixelReadbackTests` (padding,
    BGRA, half floats, regions, malformed replies, `FramePixels`), `FrameAllocationTests` (forest of 200 trees with 16
    raw-textured chunks: 0 bytes per steady frame), `NativeReadbackTests` on RADV (`ReadPixels` equals `Render` byte for byte,
    regions equal crops, the linear scene finite at the render size and half of it at render scale 0.5, a capture's replay
    reads the same pixels), `NativeRawTextureTests` on RADV (raw base colour and normal map draw byte for byte like the
    same texels as PNG; `SetPixels` makes the next frame equal to a fresh load of the new texels with the same memory
    estimate; a capture taken across an update replays byte for byte; half floats and R8 within 1.5 levels of the RGBA8
    reference; the five shapes draw normal-mapped from a height map without diagnostics).
  - Browser (`tests/visual/readback.mjs`, headless Chrome, SwiftShader, the viewer's `readback=1` probe on
    `demo=glass`, 640x440): main-thread `ReadPixelsAsync` against the page screenshot mean difference 0.000; region equal
    to the crop; linear scene 640x440 RGBA16F, all finite; a renderer created through the worker host's JSImport channel
    (`CreateAsync(JSObject)` on an `OffscreenCanvas`, run on the page's .NET runtime) drew the same scene with mean
    difference 0.000 against the main thread and `PostPixelsAsync` delivered it to a `MessagePort` (0.000); a raw texture
    read (0.643, 0, 0) and after `SetPixels` (0, 0.643, 0) on both channels; no page errors, with the Release build and the AOT build
    alike; the Pages workflow now runs it after the visual regression. Unit tier 1280 passed in Debug
    and Release (`FrameAllocationTests`, `TestCategoryTests`, `SourceLayoutTests`, `PacketGoldenTests` unchanged); Gpu tier
    67 passed and 8 skipped (samples, Blender, RenderDoc) in Debug and Release on RADV; visual regression 18 of 18 at a mean difference of 0.00
    (Release build without AOT).
  - CI: the Linux Debug unit job (with coverage) failed twice on C33's `SkyQualityTests.AMovingSunAllocatesNothingOnceThePoolIsFull`
    (2 sky maps in 600 frames, 3 required): its 0.2 ms generation budget is wall-clock time, and the busier runner made
    fewer maps. The test now runs its 200-frame rounds until three maps were made (at most 30 rounds); the zero-allocation
    assertion is unchanged.
  - Not done: the worker host was exercised on the page's runtime, not inside a dedicated `Worker` (the viewer's worker
    mode is checkpoint 4 of [PLAN-WORKER-HOSTING.md](PLAN-WORKER-HOSTING.md); done 2026-12-02: `readback.mjs` reads a real
    worker); readback is not recorded in captures (it
    changes nothing); an image that changes size needs a new `Image` (a new texture).
- CI (2026-12-01). The Windows GPU job (WARP, not gating) finished on `dfa457c` in 44.5 of its 45 minutes (Debug 22.5,
  Release 21.5; the same tests took 12 and 12.5 minutes one run earlier on a faster runner, 19.5 for Debug on `a2c00cd`).
  Nothing hung: every test was about twice as slow, and `NativeDebugViewTests` took 472 s of the 1,261 s of a
  configuration by creating a renderer and compiling the scene's pipelines for each of 19 views. It now draws every view
  with one renderer (`29b4566`).

## Evidence (2026-11-28)

- Tests: 110 passing (`dotnet test Sufficit.Graphics.slnx`). They cover core maths and
  animation, the GLB round trip, embedded/sparse/quantised glTF, required-extension rejection,
  OBJ/MTL, pendulum period against the analytic value (2π·√(2L/3g)), balance profiles under the
  same 110 N·s push (focused recovers, drunk falls), and the source layout rule.
- Assets: `sufficit-graphics inspect` loaded and round-tripped 150 production assets with no
  failure (Quaternius UAL2 with 65 joints and 43 clips, Stylized Nature MegaKit glTF and OBJ,
  Ultima GLBs) and 24 Khronos samples (sparse, morph, interpolation, recursive skeletons,
  negative scale, lights, unlit, emissive strength, texture settings).
- Browser (headless Chrome, SwiftShader WebGL2, 60 fps): DamagedHelmet and OrientationTest
  render the same as Babylon.js's own glTF loader with the same camera and lights.
  UAL2 `Walk_Carry_Loop`, Fox `Run` and CesiumMan animate with GPU skinning driven from C#.
  The balance demo reports Stable after a focused push and Fallen after a drunk push.
- Delivery: public repository https://github.com/sufficit/sufficit-graphics. The CI run on
  GitHub-hosted runners passed tests and packing. The viewer is live at
  https://sufficit.github.io/sufficit-graphics/; in headless Chrome against the live site, the
  drunk profile fell after a 110 N·s push at 60 fps with no page errors.
- NuGet: CI run 46173006343 pushed version 1.0.5 of the six packages (`Sufficit.Graphics`,
  `.Formats.Gltf`, `.Formats.Obj`, `.Physics`, `.Babylon`, `.Cli`) on 2026-11-28. A fresh console project restored `Sufficit.Graphics.Formats.Gltf` 1.0.5 from nuget.org and loaded CesiumMan (4672 triangles, 1 clip).
- WebGPU renderer (C13a): headless Chrome with SwiftShader WebGPU, 60 fps. The mean absolute
  difference from the Babylon backend over the viewport is 0.8 to 1.1 (DamagedHelmet), 2.0 to 3.1
  (OrientationTest), 1.6 to 2.3 (TextureSettingsTest) and 2.0 to 2.7 (Fox) on a 0 to 255 scale.
  CesiumMan and UAL2 animate with skinning, and the camera frames them on the rest pose. The balance demo
  falls with the drunk profile, and orbiting with the mouse reaches the C# camera. Light units were
  calibrated against Babylon: punctual radiance without a π factor. The WebGPU renderer exposed a
  bug in the Babylon backend, which applied wrapS to both axes; it is fixed. `Scene.ComputeBounds`
  now deforms skinned meshes, which corrects the CesiumMan framing. One device loss happened only with
  `--use-webgpu-adapter=swiftshader` without ANGLE SwiftShader; the adapter is kept referenced anyway.
- Real GPU: on hugodeco-desktop (Linux, Chrome 158), `navigator.gpu` exists but returns no adapter
  without the WebGPU flag, so the WebGPU renderer has not run on real hardware yet. The live viewer
  falls back to Babylon.js and says so in the status line, which was checked through the Genius
  Chrome extension. Version 1.0.6 published all seven packages, including `Sufficit.Graphics.WebGpu`.
- C13b (2026-11-28, headless SwiftShader):
  - AnimatedMorphCube deforms; the Babylon backend does not draw morph targets.
  - DamagedHelmet and UAL2 cast shadows on the ground.
  - LightsPunctualLamp uses spec units (80 to 180 cd point lights) with PBR Neutral, so the shade glows
    warm instead of clipping. Babylon looks dimmer because it divides point intensity by 4π.
  - With tone mapping on, DamagedHelmet differs from Babylon by about 6 levels.
  - 143 tests pass. Shadows cost frame rate on CPU SwiftShader (17 to 50 fps); real-GPU numbers are
    still pending (see Real GPU).
- C15a (2026-11-28, headless SwiftShader, Render Fidelity scenes: their HDRs, camera (0, 0, r), 45° fov):
  - MetalRoughSpheres: -12.51 dB RMS against the Cycles golden. Others: Babylon -11.85, model-viewer -12.50,
    Sample Viewer -12.56. Before IBL the metals rendered black.
  - DamagedHelmet: -10.7 dB against -13.7 to -14.5 dB for the others. The helmet comes out about 4.5% smaller
    and 12% darker with less red, still to investigate (camera semantics, prefilter resolution).
  - Tone mapping: the goldens use Blender's Standard transform, so the fidelity preset disables tone
    mapping; PBR Neutral alone cost 1.7 dB on the spheres.
  - The neutral studio was calibrated so a white Lambertian surface reads 1.3 facing up and 0.6 sideways
    (sun plus studio no longer overexposes).
  - Two executor bugs found and fixed: stale frame packets after `clear()` (generation guard) and a globals
    size hard-coded in JS (now carried in the packet header).
  - 162 tests pass.
- C15b (2026-11-28):
  - Forest benchmark (2,000 trees = 4,000 nodes, .NET JIT): 4,000 draws + 4,000 shadow draws at 29 ms of C# per
    frame, down to 2 instanced draws + 2 shadow draws at 4.8 ms.
  - Browser (SwiftShader, interpreted .NET WASM): 5 draws for 4,001 instances; C# 14.7 ms and JS 0.4 ms per frame.
    The 1 fps is CPU rasterization of about 1.8 million triangles in two MSAA passes.
  - Zooming in culls 4,001 to 3,233 instances; trees outside the view still cast shadows.
  - UAL2, AnimatedMorphCube and AlphaBlendModeTest unchanged. 170 tests pass.
  - CI (Release) crashed with `AccessViolationException` in `FrameBuilder.Collect`. It reproduces locally in Release
    only and disappears with `DOTNET_TC_OnStackReplacement=0` or `DOTNET_TieredPGO=0`.
  - Trigger: calling `Transform` directly on the `BoundingBox` returned by `LocalBounds(...)` inside the hot loop
    after on-stack replacement (.NET 10.0.302 SDK, x64), whether the matrix is passed by value or by `in`.
  - Workaround: keep the struct in a local and mark the per-frame methods `[MethodImpl(AggressiveOptimization)]`
    (no tiering, no OSR). After that, 4 consecutive Release runs pass and the benchmark takes 3.65 ms in Release.
  - Pending: a minimal reproduction for dotnet/runtime.
- C16a (2026-11-28):
  - The forest at 12 m/s bends the trees downwind and sways with gusts (1,908 pixels change in 0.9 s); shadows follow
    because the shadow pass uses the same deformation.
  - Trunk and crown share one bend per plant root, so they stay attached.
  - `Wind.GustFactor` (C#) and `gust()` (WGSL) are the same expression.
  - The packet header is self-describing (header, object, draw and shadow-draw sizes).
  - 183 tests pass.
- C16b (2026-11-28):
  - Lake demo (`?demo=lake`, `calm=1`): the mirror reflects trees, pillar and the gold sphere, sharp on calm water
    and broken by waves under wind.
  - Refraction shows the seabed tinted by depth; foam appears on crests and at the shore.
  - Pass order: shadow, half-resolution mirror (cw winding, clip plane), opaque, copy, water plus blended over a
    read-only depth attachment, then output.
  - Limits: one mirror plane per frame (the first visible mirror surface), and blended objects are not drawn in the
    mirror.
  - 191 tests pass.
- C16c (2026-11-28):
  - `rain=1&wind=4` on the lake shows streaks slanted by the wind over sky and scene, ripples on the water and wet,
    darker banks.
  - Up to 12,000 drops are generated in the vertex shader (no buffers); the count comes from C# in the header.
  - Fix: the output pass now un-premultiplies partially covered background pixels, which also corrects glass over
    the sky.
  - 192 tests pass.
- C16d (2026-11-28):
  - Night demo (`?demo=night`): street-lamp spot lights draw visible cones in the fog, and the shadowed lamp's cone is
    cut by a tree crown (light shafts). The point-light lantern glows with a halo.
  - Without directional lights, the first spot light casts the shadow (perspective projection, a tenth of the depth
    bias).
  - Volumetrics: 32-step ray march in the output pass with height fog, Henyey-Greenstein phase and energy-conserving
    integration.
  - A new test rejects WGSL reserved words used as identifiers. It caught `from` and `target`, which only failed in
    the browser.
  - Limits: per-pixel jitter noise inside the cones (next: half resolution plus temporal accumulation), one shadowed
    light, no point-light shadows.
  - 204 tests pass.
- C15c (2026-11-29):
  - Forest (2,000 trees): 1,251 KiB per frame before, now 32 KiB on quiet frames and 708 KiB on the first one (no
    shadow duplicates). Lake: 14.6 to 3.0 KiB. Night: 10.6 to 1.6 KiB.
  - Browser C# time on the forest: 20.2 ms interpreted, 7.9 ms with AOT. UAL2 walking: 1.1 to 0.7 ms; its objects
    are not re-sent because the joint matrices travel in their own section.
  - Release benchmark: 4.07 ms. The inverse world matrix is now cached per node.
  - All demos render as before. 206 tests pass.
- C15d (2026-11-29, Render Fidelity scenes against the Cycles, Sample Viewer and Babylon goldens):
  - ClearCoatCarPaint and ClearCoatTest show the coat reflection over the base.
  - DragonAttenuation transmits with orange absorption, less saturated: its thickness texture is not supported yet.
  - TransmissionTest shows the background through the spheres; texture rows render flat and rough transmission is
    not blurred.
  - SpecularTest: the specular factor progression and colour tint match, but black dielectric spheres reflect
    brighter than the references (open item).
  - The specular cube went from 256 to 512 and from 128 to 256 (MetalRoughSpheres stays at -12.52 dB). Mirrors use
    the sharpest mip.
  - 215 tests pass.
- C15e (2026-11-29, full Render Fidelity suite at `859c3d4` against the run of `ab27901`, dB vs Cycles, lower is closer):
  - Mean -17.05 to -17.63 on the same 85 scenarios; SpecGlossVsMetalRough renders for the first time (-15.67; Babylon
    -14.61, Sample Viewer -15.33, Filament -16.40).
  - UVs and tangents: MultiUVTest -19.21 to -27.41, TextureTransformMultiTest -12.30 to -13.76,
    NormalTangentMirrorTest -12.81 to -15.50. ClearCoatCarPaint -22.66 to -21.80: its normal map now gets its 3x
    texture transform, as the specification requires.
  - Extension textures: SheenCloth -9.35 to -19.39, SheenChair -10.51 to -18.15, TransmissionTest -14.18 to -14.61
    (striped transmission rows; blended transmissive materials keep their alpha holes), MosquitoInAmber -16.12 to
    -16.60, GlassHurricaneCandleHolder -6.46 to -7.30. DragonAttenuation's thin horns turn yellow like the reference.
  - Rough transmission: TransmissionRoughnessTest -16.99 to -17.40 (blur grows with roughness, none at ior 1).
  - SpecularTest -13.34 to -14.27: the black low-specular spheres lost their bright grazing rim.
  - Lower than before, by design: AnisotropyStrengthTest -17.05 to -15.33, AnisotropyRotationTest -14.80 to -13.13,
    AnisotropyBarnLamp -9.72 to -9.41 and IridescenceMetallicSpheres -12.96 to -11.82. The Cycles goldens show almost
    no anisotropy and no thin-film colour; the Khronos screenshots of these models show the stretched highlights and
    strong colours we now render, and Babylon.js (same bent normal) scores -15.49, -13.48 and -8.99.
  - Other scenes in the same run that moved with main (shadow and lighting work of other sessions included): BoomBox
    -12.53 to -16.29, Corset -15.87 to -18.94, SciFiHelmet -13.41 to -16.01, MorphStressTest -8.15 to -13.18.
  - Bug found while measuring: in the browser runtime the hot material refresh produced slot rows with the first lane
    copied into the next two, so materials were re-uploaded every frame with broken transforms. Fixed with scalar
    stores from locals; a test checks that an unchanged material is not re-uploaded.
  - A test keeps the scene shader within WebGPU's 16 sampled textures per stage (six in group 0, five core maps, five
    extension units). 444 tests pass in Debug and Release (40 skipped); the visual regression passes (six scenarios).
- C15f (2026-11-29):
  - Forest close-up: crisp shadows near the camera, still present far away.
  - Night spot shadow unchanged; the AlphaBlendModeTest cutout panels cast cut silhouettes on the backboard.
  - Tests check splits, finer texels in near cascades and masked casters keeping their material.
  - The executor reads cascade counts from the packet (no layout constants).
  - 219 tests pass.
- C15g (2026-11-29):
  - 230 tests pass in Debug and Release. Five new tests cover the reversed projection (near 1, far 0, distinct depths
    10 cm apart at 3 km), the frame using it, cascade blend bands, point-light faces with a skipped fixture, and the
    budget (strongest two of four lights; a light behind the camera is skipped).
  - Visual regression: forest 0.01, helmet 0.00, car paint 0.00, cutouts 0.01. Night-fog changed as intended (mean
    0.66, 0.23% of pixels): the lantern now casts the central tree's shadow on the ground and a shadow shaft in the fog.
    Its golden was updated, and the re-run gives 0.00.
  - A close-up of the lantern without fog shows tree shadows pointing away from the flame, and the globe does not darken
    its own light. A forest view at 40 m shows the far shadows fading out with no cascade seam. The lake with rain shows
    the mirror, refraction and depth-tested rain intact.
  - No WGSL or validation messages in the console.
  - Limitations: only the first spot light casts shadows; point shadows use 16-bit depth and 3x3 PCF (both addressed in
    C15k); reverse-Z keeps a finite far plane for culling.
- C15h (2026-11-29):
  - Ambient occlusion darkens trunk bases and the ground under crowns (9,111 pixels in the forest view, up to 51
    levels darker). Silhouette halos were removed by choosing the same-surface neighbour per axis.
  - Bloom gives the night lamps and lantern a soft glow.
  - Fixes: the bloom upsample has no bind group 0 unless it uses the globals (it now scales by the scatter), and the
    glow over the background is added in display space (no dark arc).
  - The cutout panels' edges are smooth with alpha-to-coverage.
  - 222 tests pass.
- C14 (2026-11-29). Blender 4.5.17 LTS and 5.3.0 on Linux, samples from `tests/samples/fetch-samples.sh`:
  - FBX files from assimp (`test/models`, BSD-3):
    - `animation_with_skeleton.fbx`: 2,112 triangles, 16 joints, 1 clip.
    - `spider.fbx`: 19 meshes, 1,368 triangles.
    - `box.fbx` and `phong_cube.fbx`: 12 triangles each.
  - USD files from usd-wg/assets (Apache-2.0):
    - `UtahTeapot.usd` (usda): 2,472 triangles.
    - `AlphaBlendModeTest.usd`: 9 meshes, 6 materials.
    - `BoxAnimated.usdz`: 2 clips, baked from the transform cache.
    - `CesiumMan.usdz`: 4,672 triangles, 19 joints, 1 clip and size 1.14 x 1.51 x 0.31 m, the same as the Khronos
      glTF. The `.usdc` inside it converts alone to the same model.
  - Each conversion takes 0.5 to 0.9 s with Blender 4.5 and up to 2.7 s with 5.3. All files pass the GLB round trip in
    `inspect`.
  - In headless Chrome (SwiftShader WebGPU), the converted CesiumMan renders textured and skinned, with its
    `skelAnim_0` clip, and no console errors.
  - Tests:
    - `BlenderConverterTests` needs no Blender. It covers discovery, arguments, the embedded script header, and a
      stand-in executable for success, script errors and timeouts.
    - `BlenderConversionTests` skips without Blender or the samples.
- C17 (2026-11-29):
  - Exactness: the 253 Draco primitives of the 16 Khronos glTF-Draco samples decode bit for bit like the reference
    decoder (DracoPy, a binding of google/draco), for indices and every attribute.
    `tests/samples/draco-reference.txt` keeps their SHA-256, and `DracoReferenceTests` checks them.
  - Coverage of those samples:
    - Connectivity: 215 standard and 36 valence edgebreaker meshes, plus 2 sequential ones (MorphPrimitivesTest).
    - Attribute decoders: 256 corner-attribute decoders with seams, and 8 prediction-degree traversals.
    - Predictions: 305 parallelogram, 8 constrained multi-parallelogram, 163 portable texture coordinates and
      251 geometric normal.
  - Against the uncompressed variants, `DracoSampleTests` matches geometry without depending on vertex order:
    - Triangle counts are equal, and every triangle exists with the same winding.
    - Positions are within a 10-bit step of the primitive's extent, and joints match.
    - Normals and texture coordinates differ only on vertices where the Draco and plain sources differ (at most 3%).
  - Unit tests without downloads (`DracoSyntheticTests`) use a grid and a cube encoded by the reference encoder:
    - Bitstreams: edgebreaker, sequential, metadata, prediction-degree traversal, and quantized normals and texture
      coordinates.
    - Checks: the reference digests, the generated geometry, the exact integer colours, a closed cube with outward
      faces, and a glTF that reads through `UseDraco()`.
    - Robustness: 300 corrupted and truncated streams raise only `DracoException`.
  - Speed: about 1 million triangles per second (all 253 primitives, 1.3 MiB, decode in 135 ms on .NET 10 x64). This
    is slower than native Draco, and fast enough for loading.
  - In headless Chrome, the viewer (WebAssembly) loads the Draco Avocado. It renders like the uncompressed one: mean
    difference 0.017 levels, with 0.009% of pixels off by more than 24.
- Tests on 2026-11-29, after the rebase on the native executor and meshopt:
  - With the samples and Blender (Release): 448 pass.
  - With the samples but no Blender (Debug): 440 pass and 8 are skipped.
  - Without either, the CI case: 408 pass and 40 are skipped.
  - `inspect` over the 40 downloaded glTF, FBX and USD files loads and round-trips every one.
- C15k (2026-11-29):
  - Spot budget: the night demo's second street lamp now casts (its tree and pole shadows on the ground and in the fog
    shaft). Night-fog golden updated in the first commit; the later commits leave it within 0.04 mean.
  - Point-shadow bias, lantern of the night demo (reach 12 m, 512 faces). Before: a fixed 0.0002 depth bias in
    perspective depth equals 1.3 cm at 2 m, 8.3 cm at 5 m and 33 cm at 10 m (quadratic), and 16-bit depth steps are
    0.6 cm at 5 m and 2.5 cm at 10 m. After: 0.4 cm per metre facing the light (0.8 cm at 2 m, 2 cm at 5 m, 4 cm at
    10 m), up to 5x at grazing angles; float depth steps are below 0.1 mm at 10 m.
  - Acne (mean |L - 3x3 mean| on captures without fog, 0..255): a lantern-lit trunk 0.532 before, 0.538 after; the lit
    ground 0.174 and 0.189. A first try with a 0.5-texel bias and 1.5 texels of face margin showed a dashed streak on the
    trunk (0.667, a cube-face seam where smooth normals hide the facet slope); 1 texel and 3 texels per side removed it.
    Trunk contacts show no gap.
  - Clusters: an offline test samples 4,000 points in a plaza of 67 lights and checks that every light reaching a point
    is listed in its cluster (10.4 lights per cluster on average). In the browser, a build that loops over every local
    light renders the `demo=lights` view pixel-identical to the clustered one (max difference 0).
  - C# per frame (Release, test host): 68 lights 0.25 ms, 260 lights 0.82 ms for an orbiting frame. Packets: 68 lights
    50 KiB first, 35 KiB orbiting (7,484 cluster words), 5.6 KiB steady; 260 lights 95 KiB, 35 KiB, 6.3 KiB. Steady
    frames with 67 lights allocate 0 bytes (the point-shadow budget no longer allocates). In the browser (interpreted
    WASM): 6 ms for 68 lights, 16 ms for 260.
  - Real GPU (AMD RDNA 2 integrated, 1280x720, uncapped; noisy, the GPU is shared): 260 lights still, clustered 26 to
    28 fps against 5 fps when every pixel loops over every light; 104 lights 32 to 37 fps. SwiftShader stays at 0 to 2
    fps for every lit scene (night 1 before and after), so it cannot rank them.
  - After the rebase on the native executor: 442 tests pass and 40 skip in Debug and Release; with libc++ on the
    library path the native GPU tests run on the AMD adapter and pass (no validation messages with clustered lights).
    The native executor reads the new header words and binds the two light buffers. Visual regression: forest, helmet, car paint and cutouts 0.00, night-fog 0.04,
    many-lights (new golden, re-run 0.00). No WGSL or validation messages.
  - Limitations: lights without a range are cut where their falloff drops below 0.005 (they used to reach everywhere);
    at most 255 lights per cluster; the cluster grid is resent whenever the camera moves (about 30 KiB); the mirror pass
    loops over every local light; fog in the many-lights scene shows the same dithering as before.
- C15l (2026-11-29):
  - `demo=glass` (sun, spot and point light over a light floor): the amber sphere (thickness 1 m, attenuation
    (1, 0.55, 0.15) at 0.6 m) casts an orange shadow, the double-sided blue pane a blue one, the green capsule a green
    sun shadow and a green spot-light pool, the lantern a faint warm cone through the sphere; the opaque crate keeps its
    grey shadow. With `tshadows=0` the glass casts nothing, as before. New visual golden `glass-shadows`; the native
    render (lavapipe) of the same view differs from it by 0.06 mean, 0.01% of pixels.
  - Khronos models under the default sun (native renders, not committed): DragonAttenuation casts a light orange shadow
    on the backdrop; the TransmissionTest spheres and the GlassHurricaneCandleHolder tint what is behind them, and the
    candle inside the holder is lit through the glass. The coloured shadows are soft: a 512 layer over the first cascade
    is coarser than the 2048 depth map, and the four-tap lookup blurs its steps.
  - Render Fidelity (shadows are off in that preset) is unchanged: TransmissionTest -14.61, TransmissionRoughnessTest
    -17.40, GlassHurricaneCandleHolder -7.30, GlassVaseFlowers -10.05, DragonAttenuation -12.31, MosquitoInAmber -16.60,
    AttenuationTest -18.77 dB, the same as the C15e run.
  - Cost: one draw per transmissive caster per reached pass (the glass demo goes from 20 to 36 draws and from 4.7 to
    5.5 KiB per frame; C# time unchanged within noise, 2.4 to 2.7 ms interpreted), one colour pass per tinted shadow
    pass, one buffer copy, and 1 MiB of texture plus 1 MiB of buffer per tint layer at 512. Tint passes add no
    allocation per frame (test). Scenes without transmissive casters send no tint section and run no tint pass.
  - Tests: 484 pass and 53 skip in Debug and Release (CI case); the native GPU tests pass on lavapipe with
    `SUFFICIT_GRAPHICS_REQUIRE_GPU=1` (the `Everything` scene replays tint passes without validation messages; the
    DamagedHelmet parity holds). Visual regression: all 8 scenarios 0.00 after writing the two new goldens.
  - Limitations: refraction does not bend or focus the shadow (no caustics); a transmissive surface does not receive
    the tint of other transmissive casters; alpha-blended materials without transmission still cast nothing; the
    volumetric fog and the water use the depth shadow only.
- Dispersion (KHR_materials_dispersion, 2026-11-29): DispersionTest and DragonDispersion from glTF-Sample-Assets
  against the screenshots in their folders (no Cycles golden). The spread matches the glTF Sample Viewer:
  `halfSpread = (ior - 1) * 0.025 * dispersion`, red at `ior - halfSpread`, blue at `ior + halfSpread`, over the volume
  thickness times the model scale. Colour fringes appear in the 2.0 and 5.0 columns and grow with the column; the 0.0
  column and the 1.0 index row show none; the dragon shows fringes on its thick body, little on horns and claws, as the
  model's README describes. The screenshot (a path tracer) shows broad rainbows across the prism faces; a screen-space
  refraction only shifts the opaque scene behind each channel, as in the Sample Viewer, so fringes appear where the
  backdrop changes. One defect fixed: the rough-transmission blur used the base index for every channel; each channel
  now uses its own index, as in the Sample Viewer. New visual golden `dispersion` (DispersionTest, fidelity preset);
  the native render differs from it by 1.91 mean, 2.39% of pixels (refraction is sensitive to rasteriser details).
- Research: [RESEARCH-SIMILAR-PROJECTS.md](RESEARCH-SIMILAR-PROJECTS.md) lists prioritised opportunities.
- Limitations: morph targets are parsed and animated in C#, but the Babylon backend does not
  draw them yet. Only one joint/weight set (`JOINTS_0`) is used. KHR_animation_pointer
  channels are skipped. KTX2 textures are passed through without a transcoder.
- C13c (2026-11-29, Linux, AMD Radeon iGPU through RADV/Vulkan, and Mesa lavapipe on the CPU):
  - Binding survey:
    - WebGPUSharp 0.5.8: MIT, Dawn BSD-3, net10.0. Dawn ships in the package for win, osx and linux, x64 and arm64.
      Its API mirrors the JS API, and releases came every one to two months in 2026 (latest 2026-10-16).
    - Silk.NET.WebGPU 2.23: MIT, but it binds a pre-1.0 `webgpu.h` (wgpu-native) through raw pointers. It was last
      released 2026-01, and its 3.0 rewrite is pending.
    - Evergine.Bindings.WebGPU ships no desktop binaries in its package; WgpuSharp is alpha.
    - Dawn is also Chrome's implementation: the same WGSL compiler (Tint) and validation as the browser. Every C#
      WGSL module compiled with no message.
    - Risks: a 0.x binding with one maintainer (only `NativeExecutor` touches it), and Linux needs libc++
      (`apt install libc++1`; the renderer says so when Dawn does not load).
  - Parity, as mean channel difference (0 to 255) and the share of pixels off by more than 24 levels; the visual-test
    tolerance is 2.5 and 2%. Browser references: the goldens (Chrome, SwiftShader WebGPU) and a capture of the same
    published viewer in headless Chrome on the same AMD GPU (`--enable-unsafe-webgpu --enable-features=Vulkan
    --use-angle=vulkan --ignore-gpu-blocklist --headless=new`).
    - The captures are not the raw canvas. The viewer's canvas is 640x441 pixels in a box 440.81 CSS pixels tall at
      y = 46.59, so Chrome resamples it vertically. The 640x442 clip also holds one row of page chrome above and below.
    - Rendering natively at 640x441 and applying the same bilinear resample:

      | Scenario | vs golden (SwiftShader) | vs Chrome on the same GPU |
      |---|---|---|
      | damaged-helmet (fidelity preset, camera (0, 0, 3), 45°) | 0.49, 0.25% | 0.35, 0.15% |
      | clearcoat-car-paint | 0.12, 0.10% | 0.10, 0.09% |
      | forest (100 trees, cascades, SSAO, bloom) | 0.38, 0.31% | 0.29, 0.29% |
      | night-fog (spot and point-light shadows, light cones, fog, bloom) | 0.26, 0.12% | 0.22, 0.12% |
      | alpha-cutout (masked and blended panels, ground) | 1.48, 0.97% | 1.14, 0.68% |

    - Without the resample (native 640x440 against the golden's canvas rows, what the unit test checks): 1.00 and
      0.98% on the helmet, 3.44 and 4.69% on the cutout, whose marble backboard holds most of the high frequencies.
    - Chrome on the GPU differs from the SwiftShader goldens by 0.04 to 0.22 (cutout 0.95), and RADV from lavapipe by
      0.20 natively, so the browser executor, the native executor and the rasterizers agree. The residue concentrates
      on silhouettes and alpha-to-coverage edges.
    - Side note for M1: in that headless Chrome, WebGPU ran on the AMD iGPU (adapter "amd rdna-2"). The viewer drew the
      forest-100 at 60 fps (C# 1.7 ms, JS 0.4 ms), the night demo at 50 fps (C# 1.0 ms, JS 0.3 ms), and the models at
      60 fps.
  - Timings (Debug CLI, RADV): adapter 0.2 to 0.4 s; loading DamagedHelmet takes 2.3 s (JPEG decoding, mipmaps and the
    IBL prefilter); the first frame plus readback takes 29 ms. Lavapipe takes 2 to 3.6 s per frame.
  - Bugs found by the port:
    - The bloom chain asked for 6 mips on targets under 64 pixels. The texture was invalid and the frame black, in
      both executors; both now clamp the chain to the size.
    - Dawn's uncaptured-error callback never reaches managed code through WebGPUSharp, so `NativeRenderer` wraps
      uploads and frames in error scopes and lists what they catch in `Messages`.
  - Tests: 323 pass in Debug and Release. The 10 new ones:
    - Without a GPU: `PacketLayout` covers every packet exactly and agrees with the test `PacketReader`; enum mapping;
      the PNG round trip; the visual-test metric.
    - With a GPU (they pass without rendering when Dawn or an adapter is missing): a lit box; every pass at 4x and 1x
      MSAA with resizes down to 48x40; switching the environment off and on; DamagedHelmet against the golden
      (`SUFFICIT_GRAPHICS_MODELS`; mean 1.00 and 0.98%, tolerance 1.5 and 1.5%). All pass on RADV and on lavapipe.
  - CI installs libc++, libunwind and lavapipe (best effort), checks that Dawn's dependencies resolve, and the GPU tests
    render there on the CPU: the test step went from 1 s to 14 s.
  - On their first CI runs, the GPU tests caught executor changes made on main that the native port did not have yet:
    the spot-shadow array and the extension texture units 7 to 16. Both are mirrored now. Natively, KTX2 textures were
    drawn white with a message until C13c7.
  - C13c7 (2026-11-29, native WebP and KTX2):
    - WebP: `TextureDecoder` reads the format from the bytes (`RIFF....WEBP`) and decodes with Sdcb.SimdCodecs.Webp
      2.1.0 (MIT, pure managed, lossy, lossless and alpha); everything else still goes to StbImageSharp. ImageSharp
      was ruled out (Six Labors split licence), SkiaSharp and the libwebp bindings for their native binaries.
    - KTX2: the same Basis Universal release and commit as the browser (`v2_50`, `9bebe16`), but its WASI build
      (`python/basisu_py/wasm/basisu_transcoder_module_st.wasm`, a plain C API instead of Emscripten's bindings, 64-bit
      memory). The project downloads it at restore, verifies its SHA-256 and embeds it unmodified; it is not committed.
      It runs in Wasmtime 50.0.1 (Apache-2.0 WITH LLVM-exception, Bytecode Alliance), whose NuGet package carries the
      runtime for win, linux and osx on x64 and arm64, so the same code runs on every desktop OS. Alternatives: no
      official native transcoder exists on NuGet; `BasisUniversal.Native` is an unofficial single-author build;
      `Ktx2.NET` ships no macOS binary; a managed port of ETC1S and UASTC would be thousands of lines to maintain.
    - Wasmtime adds about 25 MB per platform, so KTX2 lives in its own package and the native package only defines
      `IKtx2Transcoder`. Without it a KTX2 texture is drawn white and the message names the package. The CLI `render`
      enables it.
    - The executor ports `createKtx2Texture`: the device asks for the compressed-format features of the C# table that
      the adapter has, KTX2 goes to the first one (BC7 on RADV and lavapipe; ASTC or ETC2 elsewhere) when the base level
      is a whole number of 4x4 blocks, otherwise to RGBA8; every level is uploaded, and a single RGBA8 level gets its
      mips on the GPU.
    - Khronos ChronographWatch (PNG, KTX2 with ETC1S and UASTC plus Zstandard, and WebP variants), CLI at 640x440 on
      RADV against the PNG variant: KTX2 mean 0.31 and 0.16% of pixels off, WebP 0.04 and 0.00%, KTX2 without the
      transcoder 11.32 and 8.17% (white textures). Load 775 ms for KTX2 against 716 ms for PNG. The test at 320x220:
      KTX2 0.43 (BC7) and 0.39 (RGBA8), WebP 0.03, the same on RADV and lavapipe.
    - Tests: WebP lossless round trip (exact, with alpha) and lossy, PNG still through Stb, invalid KTX2 rejected,
      transcoder pinned to the browser commit, every level of an ETC1S and a UASTC file to RGBA8 (matching the source
      PNG) and to BC7, and the three GPU comparisons above. The sample-based ones skip without
      `tests/samples/fetch-samples.sh`, which now downloads ChronographWatch.
  - Transcoder lifetime (2026-11-30): `UseKtx2()` now sets `NativeRendererOptions.Ktx2TranscoderFactory`, so each
    renderer creates its own `BasisKtx2Transcoder` (with its Wasmtime store) and disposes it in `Dispose`, which is now
    idempotent. Before, the instance lived in the options and nothing released it. A transcoder passed in
    `Ktx2Transcoder` stays owned by the caller. `NativeKtx2OwnershipTests` checks both on the GPU (RADV): 508 tests
    pass in Debug and Release.

- C13c5 (2026-11-29, windowed presentation):
  - API (no new dependency in the packages): `NativeWindowHandle` carries Win32, Xlib, Wayland or Metal-layer pointers;
    `NativeRenderer.CreateForWindow` creates the Dawn surface and asks for an adapter compatible with it;
    `Present(w, h, dt)` reconfigures the surface when the size changes, renders the usual packet and draws the RGBA8
    output into the surface texture (BGRA8 or RGBA8, never sRGB, because the output pass already encodes). Outdated or
    lost surfaces skip one frame and reconfigure. `NativeRendererOptions.VSync = false` picks mailbox or immediate.
  - Sample: `samples/Sufficit.Graphics.Desktop` (not packable) with SDL3 through `ppy.SDL3-CS` 2026.1002.1 (MIT
    bindings, zlib SDL binaries for win, linux and osx in the package). Left drag orbits with the browser's sensitivity
    (motion scaled by the pixel density), the wheel zooms like the browser's `deltaY`, Space pauses, N cross-fades to
    the next clip, Esc quits; `--frames`, `--spin` and `--capture` serve scripted runs.
  - Linux desktop (GNOME on Wayland, AMD RDNA 2 iGPU through RADV): the Wayland surface presents DamagedHelmet, the
    night demo and Fox; with `SDL_VIDEO_DRIVER=x11` (XWayland) `import -window` captured Fox in two poses 3 s apart
    (the Survey clip plays). The frame rate (9 to 15 fps at 640x440 to 1280x720) is not representative: the GPU was at
    100% busy from other sessions, and offscreen renders took 40 to 200 ms per frame at the same time.
  - Xvfb (`:97`, lavapipe; RADV cannot present without DRI3): xdotool drag of 200 px rotated the helmet, six wheel
    clicks zoomed out, resizing the window to 900x520 reconfigured the surface (aspect correct), Esc exited with no
    messages. 18 to 27 fps on the CPU.
  - Tests: `NativePresentTests` presents into a BGRA8 texture standing in for the surface and checks every pixel
    against the offscreen output (RGB swizzled, alpha 255); `Present` without a window throws; handle factories keep
    their pointers. The present shader joined `WgslSourceTests`.
- C13c6 (2026-11-29, CI): `ci.yml` gained a `native-gpu` matrix (windows-latest, macos-latest) next to the Ubuntu job.
  `NativeGpu` reports GPU tests as skipped without an adapter; `SUFFICIT_GRAPHICS_REQUIRE_GPU=1` (set by the matrix, and
  on Ubuntu once Dawn's libraries resolve) turns that into a failure. Every job downloads DamagedHelmet, so the parity
  test runs on each OS. Branch run [46328346889](https://github.com/sufficit/sufficit-graphics/actions/runs/46328346889):
  - Windows: `microsoft | warp | Microsoft Basic Render Driver | D3D12` (no GPU on the runner); every native test
    renders, DamagedHelmet against the golden 0.19 and 0.13%; GPU tests take 5 to 12 s each on WARP. The windowed
    sample builds.
  - macOS: `apple | Apple Paravirtual device | Metal driver on macOS 26.7.2 | Metal`; DamagedHelmet 0.18 and 0.13%.
  - Ubuntu: lavapipe, all native tests required and passing (locally 0.27 and 0.17%).
  - 466 tests pass and 40 skip on Linux and macOS (Release); Windows skips one more, the pre-existing Blender stand-in
    test. On main, `3f2d8a4` passed the same three jobs in
    [46328851929](https://github.com/sufficit/sufficit-graphics/actions/runs/46328851929) and published.
- C13c9 (2026-11-29, integer canvas): the viewer's line height is now 20 px instead of 1.4, so the bar is 47 px, the
  status line 33 px and the canvas exactly 640x440 at y = 47 in the 640x520 test viewport (measured in headless
  Chrome). The goldens were regenerated (all six inspected: forest, night fog, many lights, helmet, car paint, cutouts;
  no page chrome in the edges) and a second run matched them at 0.00. Native renders at 640x440 now compare with the
  goldens directly, with no resample:

  | Scenario | RADV | lavapipe | before (resampled capture) |
  |---|---|---|---|
  | damaged-helmet | 0.24, 0.13% | 0.27, 0.17% | 1.00, 0.98% |
  | clearcoat-car-paint | 0.04, 0.01% | 0.03, 0.01% | |
  | forest | 0.12, 0.05% | 0.07, 0.03% | |
  | night-fog | 0.07, 0.01% | 0.06, 0.01% | |
  | alpha-cutout | 0.98, 0.77% | 0.61, 0.30% | 3.44, 4.69% |

  The parity test drops the row cropping and tightens from 1.5 and 1.5% to 0.75 and 0.6%; the CLI's default height is
  440.
- C13c8 (2026-11-29): a repro showed the callback never runs while an error scope sees the same error. The cause is in
  WebGPUSharp's trampoline, which casts the user data to `Action<DeviceHandle, ErrorType, ReadOnlySpan<byte>>` while
  the public field is `Action<ErrorType, ReadOnlySpan<byte>>`; the `InvalidCastException` is swallowed. The issue text
  is in [upstream/webgpusharp-uncaptured-error.md](upstream/webgpusharp-uncaptured-error.md), not filed.

## Decisions

- glTF 2.0 is the interchange format of reference. Other formats convert into the
  same scene model.
- FBX and USD are not parsed in the browser: the Autodesk SDK is proprietary, Assimp is native code, and USD needs
  composition. Both go through offline conversion with Blender to GLB (C14).
- Compressed glTF is decoded in C# so that it also works in WebAssembly. Draco is a port of the reference decoder (C17).
  Meshopt and KTX2 belong to M10 in [PLAN-MARKET-EVALUATION.md](PLAN-MARKET-EVALUATION.md).
- `System.Numerics` types and conventions (row vectors, `Matrix4x4.M41..M43` translation).
  glTF column-major arrays map element-by-element to `Matrix4x4` fields.
- Right-handed, +Y up, metres, like glTF. The Babylon backend enables
  `useRightHandedSystem`.
- Default gravity 9.8 m/s², configurable per simulation.
- 2026-11-29 (C13c): the desktop backend replays the browser packet through WebGPUSharp over Dawn, not a second
  renderer. `FrameBuilder`, `GpuResources`, the WGSL and the IBL preparation are shared, and the native executor is a
  port of the JS one, kept in step with it (AGENTS.md). The native project reads WebGpu internals through
  `InternalsVisibleTo`; extracting a browser-free core assembly can wait until a third executor exists.
- 2026-11-29 (C13c5): windows come from the application. The packages take platform handles (`NativeWindowHandle`)
  and depend on no windowing library; the sample uses SDL3 through `ppy.SDL3-CS` (MIT, maintained by the osu! team,
  natives in the package, `SDL_Metal_GetLayer` covers macOS). Silk.NET.Windowing 2.23 was the alternative; its 2.x line
  is in maintenance while 3.0 is rewritten, and it would still need Objective-C calls for the Metal layer.
