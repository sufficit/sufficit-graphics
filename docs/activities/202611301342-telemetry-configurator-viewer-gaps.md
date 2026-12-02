# Telemetry and debugging, configurator, viewer gaps (C18 to C20)

Period: 2026-11-30. Telemetry and debugging (T1 to T13 of
[RESEARCH-RENDERER-COMPARISON.md](../RESEARCH-RENDERER-COMPARISON.md)), material variants and annotations, and the
viewer gaps (GPU instancing, diffuse transmission, shadow maps on first use). Moved from `docs/PLAN-GRAPHICS.md` on
2026-12-02 when the plan was consolidated; the text is the checkpoint record as written at the time (later checkpoints
may supersede statements about then-current behaviour). The active plan is [PLAN-GRAPHICS.md](../PLAN-GRAPHICS.md).

## Checkpoints

- [x] C18. Telemetry and debugging (opened 2026-11-30; first phase, T1, T4, T5 and the first part of T6, done
  2026-11-30; second phase, T3, T6, the T5 budget, T2, T12, T8 and T7, done 2026-11-30; third phase, the leftovers
  (gauges, device texture limit), T13, T9, T10 and T11, done 2026-11-30, which closes the checkpoint). Comparison and designs:
  [RESEARCH-RENDERER-COMPARISON.md, "Improvement opportunities"](../RESEARCH-RENDERER-COMPARISON.md#improvement-opportunities)
  (T1 to T13). Passes as data, fidelity registration and the `FrameBuilder` split stay under M4, M9 and M13 in
  [market evaluation](202611301442-market-evaluation.md).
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
  [RESEARCH-RENDERER-COMPARISON.md](../RESEARCH-RENDERER-COMPARISON.md).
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
  [RESEARCH-RENDERER-COMPARISON.md](../RESEARCH-RENDERER-COMPARISON.md) and lazy shadow maps.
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
