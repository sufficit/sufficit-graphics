# Forest rendering on the Galaxy A51 and the cost of redrawing static shadows

Two follow-ups to [worker hosting](202612021321-worker-hosting.md) and
[animated shadows](202612020218-shadows-sun-readback-shapes.md). Renderer baseline `b6b0260`.

## Forest on the main thread and in a dedicated worker

The Galaxy A51 (Mali-G72) used Chrome, the deployed AOT viewer at `74f163c`, and
the [same forest scene](https://sufficit.github.io/sufficit-graphics/?demo=forest&count=2000&dynres=0&dpr=1).
The only query change between modes was `worker=0` or `worker=1`. CDP sampled the
status of one reused tab. At 411 × 650 both modes reported three draws, 3,736 main-pass
instances and two cached shadow maps.

The first series used eight visits in the order M/W/W/M/W/M/M/W (M = main thread,
W = worker). Each visit warmed up for 10 s after its first GPU reading, then supplied
five status readings 4 s apart. All 40 samples are included.

| Median of 20 status readings per mode | Main thread | Worker |
|---|---:|---:|
| Sum of GPU pass times (ms) | 30.54 | 30.54 |
| Opaque (ms) | 24.96 | 25.56 |
| Bloom (ms) | 2.66 | 1.80 |
| Output (ms) | 1.64 | 1.70 |
| Ambient occlusion (ms) | 1.70 | 1.77 |
| C# / JS (ms) | 27.00 / 1.70 | 27.65 / 3.15 |
| Frames/s | 32 | 31 |

Each mode had five readings above 100 ms. Across the four adjacent pairs of visits,
the differences between their median GPU readings (worker minus main) were −155.52,
−0.59, +3.48 and +126.82 ms. The opaque pass accounted for most of the large excursions.
Pass medians are calculated independently and need not sum to the median total.

A second series fixed warm-up at 45 s and ran W/M/M/W, again taking five readings 4 s
apart per visit. Median GPU time was 46.86 ms on the main thread and 39.88 ms in the worker
(20.5 and 28 frames/s). The two paired median differences were −1.64 and −13.37 ms.
The page's main thread spent 76.56% and 1.68% of the measured windows in tasks respectively
(CDP `Performance.getMetrics`). One worker sample still exceeded 200 ms after warm-up.
The phone ran at different GPU clock speeds during these visits. Among readings followed by
a 683 MHz clock sample, GPU medians were 47.45 ms (8 main-thread samples) and 47.19 ms
(3 worker samples). The clock was sampled after the GPU timestamps and was not locked.

**Decision.** The repeat runs did not reproduce a persistent 5–10% worker penalty.
The worker freed the page thread. GPU pass times varied within and across visits in
both modes. The observed clock variation and occasional long opaque passes limit how small
a difference these data can resolve. Keep the existing worker rendering path.

The GPU total in this viewer is the sum of timestamped render and compute passes in the
last measured frame. It excludes display presentation and time between passes. On a
tile-based GPU, work can also be attributed to an earlier pass. The output-pass
timestamp alone cannot establish the cost of presenting an OffscreenCanvas.

## Static geometry in a dirty cascade

The native renderer used the AMD RDNA 2 integrated GPU (RADV, Vulkan timestamps), the seeded
2,000-tree forest and a unit box at (0, 1, 0). On alternating frames the box moved 0.2 m along X.
The camera and light stayed fixed. The image was 600 × 400 with one sample, 1,024² depth maps,
no environment or ground. The camera targeted (0, 1, 0) at radius 45, alpha π/2, beta 1.1, far 400.
Three interleaved blocks per variant each rendered 24 frames and discarded the first eight.
The figures below are medians over the 48 remaining frames per variant. Counts come from the
shadow section of the frame packet. GPU times come from the native executor.

| Shadow casters | Dirty layers | Shadow draws | Shadow instances | Cascade GPU ms | Sum of GPU pass times, ms |
|---|---:|---:|---:|---:|---:|
| Forest and moving box | 1 | 3 | 2,728 | 1.278 | 3.998 |
| Four boundary trees and moving box | 1 | 3 | 3 | 0.066 | 3.310 |
| Forest and stationary box | 0 | 0 | 0 | 0 | 3.342 |

The second variant kept the same visible trees and assigned an empty `Node.ShadowMesh` to the
trunks and crowns of all but trees 0, 44, 1980 and 1999. Keeping those four preserved the
cascade fit. This isolated 1.212 ms of shadow rasterization, but changed the image. It measures
the work a split could avoid before paying to restore static depth.

A separate WebGPU probe on the same GPU allocated two `depth16unorm` arrays and filled
the source with sloped depth. It compared clearing and drawing a 32 × 32 patch with copying
the full layer, loading it and drawing the patch. Two timestamped compute-pass boundaries
enclosed 20 repetitions per sample. Six ABBA rounds followed one warm-up round.
The median per-round cost difference was 0.257 ms for one 1,024² layer and 0.373 ms for two.
The extra static texture requires 2 MiB per layer at this resolution, before driver overhead.

On the Galaxy A51 the same isolated probe used five ABBA rounds of eight repetitions per sample.
The median paired difference was +0.020 ms for one layer and +0.049 ms for two. These
quantized timestamps cover repeated copies of the same texture and a small depth draw.
A real scene shades from the resulting map, while this probe only copies and draws depth.
The mobile cost of compositing shadows in a full scene remains unmeasured.

### Composing the same shadows in a native prototype

A scratch native executor baked the rigid forest into its own cascade array. When the
moving box dirtied a layer, it copied the stored depth into the live layer and drew the box
with a depth load. It rebuilt the static layer whenever the projection changed bitwise.
Three 1,024² `depth16unorm` layers added 6 MiB of nominal texture storage. The prototype
identified the box by its unique mesh. The static geometry, materials and light were fixed.

Four interleaved blocks per mode rendered 40 frames each and discarded the first 12
(112 measured frames per mode and camera path). GPU timing ran from a leading timestamp
through the output pass, **including the copy**. Wall time includes submission and synchronous
readback of the 600 × 400 output. Values are medians, with full redraw first and split second.

| Camera | Shadow interval, ms | Whole GPU interval, ms | Render with readback, ms |
|---|---:|---:|---:|
| Fixed | 0.721 → 0.262 | 3.604 → 2.949 (−18.2%) | 5.254 → 5.382 |
| Alternating alpha between π/2 and π/2 + 0.02 radians | 0.983 → 1.638 | 3.801 → 4.456 (+17.2%) | 5.583 → 6.046 |

All 448 accepted frames matched their RGBA8 references exactly. With no ground in the
timed scene, removing the box shadow alone produced no visible difference. A second
scene put a 3 m box over a 160 m floor. Its two positions matched the full redraw exactly.
Omitting only the moving shadow changed 932 and 469 pixels. Omitting only the static
shadows changed 71,775 and 71,685. The camera-change parity check also passed.

**Decision.** Keep the current default. A selective cache is worth considering for a
consumer with persistently stable light projections, substantial static depth work and a
moving minority of casters. Changing projections reversed the GPU gain, and even the fixed
camera did not improve the synchronous readback wall time. Shipping a selective cache would
require general caster classification and invalidation (including material, geometry, pose,
wind, light and resource changes), both executors, and equivalent browser and mobile scene
tests. This measurement used the split only in the native prototype.

## Worker diagnostic during a frame

The worker visual run exposed a separate first-frame failure in the 120-character crowd:
Chrome rejected the globals upload with `GPUQueue.writeBuffer: Data offset is too large`.
The screenshot matched the golden because a later frame recovered. The isolated scenario
reproduced the error. Instrumentation showed a 141,008-byte packet view becoming a
zero-byte detached view during synchronous pipeline compilation, before its first upload.

The dedicated worker calls managed diagnostics through a direct JS export. Reporting the
first compile while the executor was reading a view into WASM memory allowed .NET to grow
the heap and detach the view. The worker host now yields one microtask before dispatching a
diagnostic. This lets the synchronous draw release the borrowed view, keeps the zero-copy
packet path, and applies to every worker diagnostic. The instrumented A/B passed with the
bridge change. The worker comparison above was collected on the previously deployed build.

## Validation

- Debug and Release each passed 1,327 unit tests and 68 GPU tests, with Dawn required and the
  parity models present. The explicit filters for frame allocations, test categories and packet
  goldens passed 165 tests per configuration. All 69 packet frames across 16 scenarios matched.
- The AOT readback probe passed on the main thread, via the worker host and in the dedicated
  worker. Main-thread and worker images had mean difference 0.000. Both measured zero managed
  bytes per steady frame.
- The rebuilt AOT viewer passed all 18 visual scenarios on the main thread and all 18 in the
  worker, including crowd, with no page errors. All 15 readback checks passed.
