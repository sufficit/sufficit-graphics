# Foundations, formats and the native executor (C1 to C14, C16, C17)

Period: 2026-11-28 to 2026-11-30 (C13c closed on 2026-11-30 at `de00068`). Repository, scene model, glTF/OBJ readers,
physics package, CI and NuGet publication, the first WebGPU renderer, the desktop executor over Dawn, FBX/USD through
Blender, Draco in C#, and the frozen nature effects. Moved from `docs/PLAN-GRAPHICS.md` on 2026-12-02 when the plan was
consolidated; the text is the checkpoint record as written at the time (later checkpoints may supersede statements about
then-current behaviour). The active plan is [PLAN-GRAPHICS.md](../PLAN-GRAPHICS.md).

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
    when one exists; the original draft is in [upstream/webgpusharp-uncaptured-error.md](../upstream/webgpusharp-uncaptured-error.md).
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

## Evidence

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
- Research: [RESEARCH-SIMILAR-PROJECTS.md](../RESEARCH-SIMILAR-PROJECTS.md) lists prioritised opportunities.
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
  is in [upstream/webgpusharp-uncaptured-error.md](../upstream/webgpusharp-uncaptured-error.md), not filed.
