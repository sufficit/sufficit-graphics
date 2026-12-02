# Animated shadows, moving sun, readback and shapes (C32 to C34)

Period: 2026-12-01 to 2026-12-02. Shadow cost with animated casters, the cost of a moving sun on mobile, pixel readback,
raw texel images and more mesh primitives. Moved from `docs/PLAN-GRAPHICS.md` on 2026-12-02 when the plan was
consolidated; the text is the checkpoint record as written at the time (later checkpoints may supersede statements about
then-current behaviour). The active plan is [PLAN-GRAPHICS.md](../PLAN-GRAPHICS.md).

## Checkpoints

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
    linearly without the 1/π, and [GAME-INTEGRATION.md](../examples/GAME-INTEGRATION.md) gives the intensity that matches one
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
    mode is checkpoint 4 of [worker hosting](202612021321-worker-hosting.md); done 2026-12-02: `readback.mjs` reads a real
    worker); readback is not recorded in captures (it
    changes nothing); an image that changes size needs a new `Image` (a new texture).
- CI (2026-12-01). The Windows GPU job (WARP, not gating) finished on `dfa457c` in 44.5 of its 45 minutes (Debug 22.5,
  Release 21.5; the same tests took 12 and 12.5 minutes one run earlier on a faster runner, 19.5 for Debug on `a2c00cd`).
  Nothing hung: every test was about twice as slow, and `NativeDebugViewTests` took 472 s of the 1,261 s of a
  configuration by creating a renderer and compiling the scene's pipelines for each of 19 views. It now draws every view
  with one renderer (`29b4566`).

## Delivery

- C32: `59973e7`, [CI #116](https://github.com/sufficit/sufficit-graphics/actions/runs/46666732771), `1.0.116`.
- C33: `2169bc4`, [CI #117](https://github.com/sufficit/sufficit-graphics/actions/runs/46800056036), `1.0.117`.
- C34: `d08a19a` ([CI #118](https://github.com/sufficit/sufficit-graphics/actions/runs/46812093380): the Debug unit job failed on the sky allocation test and nothing was
  published), then `b655b6c` (the test waits for three maps), [CI #119](https://github.com/sufficit/sufficit-graphics/actions/runs/46816193537), `1.0.119`.
