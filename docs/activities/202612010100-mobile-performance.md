# Mobile GPU performance (C21 to C26)

Period: 2026-11-30 to 2026-12-01. Shader specialisation, ambient occlusion and pipeline compile hitches, the mobile
quality profile, dynamic resolution and half precision, the canvas under dynamic resolution, local lights and shadow map
caching, and capture variants, measured on a Samsung Galaxy A51 (Mali-G72). Moved from `docs/PLAN-GRAPHICS.md` on
2026-12-02 when the plan was consolidated; the text is the checkpoint record as written at the time (later checkpoints
may supersede statements about then-current behaviour). The active plan is [PLAN-GRAPHICS.md](../PLAN-GRAPHICS.md).

## Checkpoints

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
    every dB figure in [FIDELITY-RESULTS.md](../FIDELITY-RESULTS.md) stands. `tools/bench/gpu-bench.mjs --gpu real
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
    [FIDELITY-RESULTS.md](../FIDELITY-RESULTS.md) stands.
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
    [worker hosting](202612021321-worker-hosting.md)). Native: not applicable; a window or an offscreen target is sized by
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
    [FIDELITY-RESULTS.md](../FIDELITY-RESULTS.md) stands.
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

## Delivery

CI runs on `main` (packages are published as `1.0.<run number>` when the Linux jobs pass; Windows and macOS jobs do
not gate):

- C21: `008e905`, [CI #98](https://github.com/sufficit/sufficit-graphics/actions/runs/46511510239), `1.0.98` (macOS unit job cancelled, not gating).
- C22: `fa963d3`, [CI #99](https://github.com/sufficit/sufficit-graphics/actions/runs/46524338937), `1.0.99`.
- C23: `4f2341b`, [CI #100](https://github.com/sufficit/sufficit-graphics/actions/runs/46543156859), `1.0.100` (Windows jobs failed, not gating).
- C24: `d1cb3ed` and the record `a62ee4a`, [CI #102](https://github.com/sufficit/sufficit-graphics/actions/runs/46550602295), `1.0.102`.
- C25: `9f45ec6` to `6ad7b97`, CI #103 to #107, `1.0.103` to `1.0.107` ([CI #107](https://github.com/sufficit/sufficit-graphics/actions/runs/46563997498); Windows and
  macOS GPU jobs failed, not gating).
- C26: `1c94bba`, `e691ff1`, `6a5cd20`, record `39c3acf` ([CI #108](https://github.com/sufficit/sufficit-graphics/actions/runs/46570958068): the Debug unit job failed and
  nothing was published), then `05eedcf` ([CI #109](https://github.com/sufficit/sufficit-graphics/actions/runs/46572598544), `1.0.109`).
