# Selective full-resolution fog for narrow spotlights

The [radial spacing experiment](202612031214-fog-radial-spacing.md) preserved the narrow beam in a camera orbit,
but its fine grid took longer than the 16-step control on the Galaxy A51. This experiment keeps the cheaper grid
(8-pixel tiles, 128 quadratic depth intervals, one midpoint per interval, 150-metre extent) and switches to the
renderer's 32-step shadowed fog integration for selected pixels.

## Pixel selection

The benchmark tests the segment from the camera to the visible surface against each local spotlight with an outer
half-angle of at most 20 degrees. An intersection with any such cone selects the full-resolution path. The axial
range cap conservatively includes the light's spherical range. An unbounded light has no far cap. Rays extending
beyond the grid keep the existing 32-step fallback. Every frame still builds the entire volume. A separate
black-and-white mask reports the fraction of the image selected, including rays beyond the grid.

The 20-degree cutoff is an experimental choice. Classification uses the frame's light records, so it follows a
light as it moves. Scanning every local light in the compositor also adds work in scenes with many lights. The
experiment changes only the [benchmark probe](../../tools/bench/froxel/README.md).

## Quality criteria

We repeated the [shadowed spotlight orbit](202612031145-fog-shadow-isolation.md) at 512 × 384 pixels. A false jump
is a change greater than eight 8-bit levels in any RGB channel where the 256-step reference changes by at most one
level in every channel. Counts are summed over four transitions between five poses. To qualify for a mobile timing
run, the candidate must record at most 195 false jumps at extinction 0.00719 and a lower mean largest-channel error
than the 16-step control inside the fixed-pose beam mask.

The fixed camera azimuth was −0.07 radians. Orbit poses 1 through 5 added 0.015 radians per increment. For the
separate moving-light sequence the camera stayed fixed and the spot rotated by 0.012 radians per increment about
the Y axis. The static beam mask selects pixels where suppressing local scattering in the 32-step image changes at
least one RGB channel by eight levels or more. It contained 32,580 pixels at the lower extinction and 36,009 at the
higher extinction.

## Where the first variant flickered

During the first low-density transition, the hybrid produced 259 false jumps. Of these, 42 stayed on the 32-step
path at both poses, 19 crossed the selection boundary, and 198 stayed on the grid at both poses. All 198 lay within
six pixels of the union of the two poses' masks. To isolate the seam, an offline comparison selected between the
captured 32-step image and grid image using a dilated mask for each pose. A four-pixel margin gave 53 jumps on this
transition. Six- and eight-pixel margins each gave 42. These are image-space diagnostics; they exclude the GPU cost
of computing a wider selection.

The guarded variant widens the geometric selection in world space. It bounds the angular difference to a
neighboring tile ray using the frame's projection and the grid dimensions. Multiplying this bound by the furthest
relevant distance on the segment gives the radius used to expand the cone test. This can select more pixels than an
eight-pixel dilation of the final mask, especially near the cone tip or a depth discontinuity. It uses the same
32-step shader, coarse volume, shadows and fog parameters as the first variant.

## Desktop results

| Method | Orbit jumps at 0.00719 | Orbit jumps at 0.02876 | Static beam error at 0.00719 | Static beam error at 0.02876 |
|---|---:|---:|---:|---:|
| 16 steps | 195 | 528 | 7.577 | 13.341 |
| 32 steps | 110 | 286 | 3.164 | 5.562 |
| Coarse grid | 4,677 | 11,278 | 4.215 | 7.546 |
| Hybrid | 782 | 1,196 | 3.164 | 5.562 |
| Hybrid with tile margin | 110 | 286 | 3.164 | 5.562 |

In the fixed low-density frame, the hybrid selected 42,827 of 196,608 pixels (21.8%) for 32-step integration. The
margin increased that to 59,751 pixels (30.4%). The guarded variant qualified for a mobile timing run on the
combined static and moving-camera criteria.

With the spotlight moving and the camera fixed, the guarded variant and 32 steps each recorded 715 false jumps at
low extinction and 1,502 at high extinction. The 16-step controls recorded 1,927 and 5,304. The coarse grid alone
did better on this particular metric in the lower-density light sequence (620), despite its much worse camera
orbit. Across both densities and all 11 poses, selecting each pixel from the independent grid or 32-step frame
according to its mask reproduced the two hybrid outputs exactly. [Transition counts and static
errors](data/fog-hybrid-orbit.csv) and [mask coverage and reconstruction errors](data/fog-hybrid-masks.csv).

## Galaxy A51

Chrome 158 on ARM Bifrost ran the [deployed Ultima
build](https://github.com/sufficit/sufficit-game-ultima/commit/4af4c2407dff00b83d933a03965f38c9a711c24d) with 25
chunks, a fixed world instant, 4× MSAA and both HDR and canvas pinned to 822 × 1554. Each visit used four blocks in
the order control, hybrid with margin, hybrid with margin, control. After switching modes, the collector waited 2.2
seconds and discarded three matching GPU timestamps before keeping 12. Both volume construction and composition
count towards output time. P95 uses nearest rank. The 103 × 195 × 129 RGBA16Float volume uses 19.77 MiB of nominal
texel storage at the game resolution.

| Ultima mode | Frames | Total GPU median / p95 (ms) | Output median / p95 (ms) |
|---|---:|---:|---:|
| 16 steps | 24 | 293.24 / 353.24 | 209.09 / 270.79 |
| Hybrid with tile margin | 24 | 131.43 / 138.02 | 58.79 / 59.31 |

The individual block medians were 234.29, 131.79, 131.14 and 311.39 ms. The last control was slower than the first.
Even the faster control exceeded both hybrid blocks. The frame contained zero local lights, and the selection mask
was black at all 1,277,388 pixels. This measures the grid path in the game. It leaves the cost of the
full-resolution beam path to the second scene.

The second workload rendered the fixed spotlight scene on the phone with a 512 × 384 canvas, matching HDR size, 1×
MSAA and one local spotlight. The 64 × 48 × 129 volume occupied 3.02 MiB. The mask selected 59,751 pixels (30.4%),
exactly matching the desktop fixture. We compared against the 16-step control first and used a separate visit for
the 32-step control.

| Spotlight visit and mode | Frames | Total GPU median / p95 (ms) | Output median / p95 (ms) |
|---|---:|---:|---:|
| First visit, 16 steps | 24 | 51.315 / 51.839 | 42.336 / 44.827 |
| First visit, hybrid with tile margin | 24 | 51.053 / 53.674 | 42.893 / 44.302 |
| Second visit, 32 steps | 24 | 86.311 / 86.770 | 77.660 / 80.282 |
| Second visit, hybrid with tile margin | 24 | 50.332 / 52.494 | 42.795 / 43.713 |

With the beam present the hybrid's median was within 0.3 ms of 16 steps, with a slightly higher p95. Against 32
steps it reduced median GPU time by 41.7%. Both 32-step control blocks had similar medians (86.573 and 86.245 ms)
and the mask was identical between visits. [Individual GPU timestamps for the three
visits](data/fog-hybrid-a51.csv).

## Decision and validation

Keep the hybrid in the benchmark. It improves the tested beam metrics over 16 steps at comparable median GPU cost.
It also beats 32 steps on time while matching the measured beam quality. The accelerator was one Galaxy A51, and
the mixed workload contained a single narrow spot covering about 30% of the image after the guard. Performance with
several overlapping lights, many point lights, higher coverage, or other GPUs remains unmeasured. The additional
memory at the game's resolution is material, and both workloads still exceeded 33.3 ms per frame.

The normal and scaled benchmark pipelines compiled in Chrome/SwiftShader for 1× and 4× MSAA. Debug and Release each
passed 1,343 unit and 78 required GPU tests. The optional RenderDoc capture was skipped. All 167 focused packet,
allocation and category tests, 42 sample tests, and 18 visual scenarios in each browser host passed.
