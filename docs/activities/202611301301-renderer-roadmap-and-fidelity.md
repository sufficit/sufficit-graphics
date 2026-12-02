# Renderer roadmap and fidelity (C15a to C15l, R1 to R7)

Period: 2026-11-28 to 2026-11-30. The renderer roadmap of
[RESEARCH-RENDERER-COMPARISON.md](../RESEARCH-RENDERER-COMPARISON.md) (R1 to R7): image-based lighting and HDR, culling
and instancing, delta packets and WASM AOT, KHR material extensions, cascaded and local shadows, image quality, visual
regression in CI and the Render Fidelity suite. The DamagedHelmet gap was closed on 2026-11-30 under M9 ([market
evaluation](202611301442-market-evaluation.md)); the Khronos listing is the only part still open. Moved from
`docs/PLAN-GRAPHICS.md` on 2026-12-02 when the plan was consolidated; the text is the checkpoint record as written at
the time (later checkpoints may supersede statements about then-current behaviour). The active plan is
[PLAN-GRAPHICS.md](../PLAN-GRAPHICS.md).

## Checkpoints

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
    Viewer -17.60 and Filament -18.24 (lower is closer). Full table in [FIDELITY-RESULTS.md](../FIDELITY-RESULTS.md).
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
- C15 (umbrella). Renderer roadmap from [RESEARCH-RENDERER-COMPARISON.md](../RESEARCH-RENDERER-COMPARISON.md): R1 image-based lighting with a neutral default environment, R2 HDR target and output pass, R6 instancing and culling, R3 KHR material extensions, R5 cascaded shadows, R4 specular anti-aliasing and post effects, R7 fidelity goldens in CI.
  Status 2026-11-30: R1 to R6 done; R7 done except the listing, which waits for the Khronos review of
  [glTF-Render-Fidelity-Generator#6](https://github.com/KhronosGroup/glTF-Render-Fidelity-Generator/pull/6) and then the
  website's `engines.json`. The listing stays open in [PLAN-GRAPHICS.md](../PLAN-GRAPHICS.md#pending).

## Evidence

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
