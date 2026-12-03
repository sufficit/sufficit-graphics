# Half-resolution volumetric fog on the Galaxy A51

## Experiment

A tab-local prototype ran on the [deployed Ultima Graphics route](https://github.com/sufficit/sufficit-game-ultima/commit/6217f7f7bde475fae3a79dcc6f7b283d499c70bf),
on the main thread with GPU timing and a fixed world instant (1796212800000 ms since epoch).
The Galaxy A51 used Chrome and the ARM Bifrost WebGPU adapter. The game loaded 25 chunks with fog active.
The canvas and HDR target were both pinned to 822 × 1554. Both variants used the 32-step
[production fog function](https://github.com/sufficit/sufficit-graphics/commit/b632d6f).

- **Reference:** evaluate scattering and transmittance at every output pixel.
- **Half resolution:** evaluate both at the top-left full-resolution pixel of each 2 × 2 cell. Store RGB scattering
  and transmittance in a 411 × 777 RGBA16Float target. For each full-resolution pixel, gather up to four neighboring fog
  samples using bilinear weights divided by `1 + r²`, where `r` is the absolute difference in view depth divided by
  `max(0.025 × centerDepth, 0.001)`. Use the same sky-depth sentinel on both sides. Apply the reconstructed fog
  in the original output shader. Geometry, HDR, occlusion, bloom, and the canvas retain their original resolution.

Each camera condition used four blocks in full/half/half/full order. The moving camera received alternating horizontal
drag input along a sinusoidal path. Each block had four seconds of warm-up and discarded two further timing samples.
Each table entry is a median of the next 12 timed frames. The output timestamp begins before fog integration and ends
after full-resolution composition. Total GPU time sums the game's timestamped passes. Readback captures ran separately.

| Camera | Block | Output (ms) | Total GPU (ms) |
|---|---|---:|---:|
| Fixed | Reference | 751.63 | 844.63 |
| Fixed | Half | 221.45 | 314.64 |
| Fixed | Half | 221.48 | 315.26 |
| Fixed | Reference | 750.22 | 843.81 |
| Moving | Reference | 738.43 | 832.80 |
| Moving | Half | 219.09 | 314.11 |
| Moving | Half | 219.19 | 313.36 |
| Moving | Reference | 728.60 | 825.92 |

The combined fog and composition cost fell by about 70%, and total GPU time fell by about 62–63%.
The remaining 313–315 ms per frame is still far above a 30 fps frame budget. These are timestamps on one
device in one outdoor scene, with a fixed player position and world lighting.

## Paired images

The experiment replayed the output twice in one frame using identical HDR, depth, shadows and uniforms.
Each image had 1,277,388 pixels. On the fixed view the mean of the largest per-pixel RGB channel difference
was 0.49 on an 8-bit scale. The 99th percentile was 5, the maximum was 12, and 109 pixels differed by
more than 8. At edges (at least 12 levels of RGB contrast with a left or upper neighbor), the mean was 1.27.
The crop shows foliage and thin branches in the 48 × 48 tile with the highest mean difference, plus its surroundings.

![Reference, prototype and eightfold absolute difference in a foliage crop](../images/a51-half-resolution-fog-crop.png)

At four additional camera positions the 99th percentile ranged from 2 to 5 and the largest difference was 13.
Four more pairs captured during a continuous camera sweep had a 99th percentile of 1–5 and a maximum of 8.
Across three transitions, 32,490 pixel comparisons changed by at most one level in the reference.
None of those changed by more than eight levels in the prototype. Readback separated the sweep captures
by roughly five seconds. That sparse check cannot establish consecutive-frame flicker or rule out halos
under different lighting, denser fog, or more complex foreground geometry.

## Decision and validation

The measurement supports half-resolution fog as a candidate for a mobile quality option. The production renderer
keeps the existing path. A shipping implementation would need native parity, dynamic-resolution and MSAA coverage,
and consecutive-frame checks with thin foreground silhouettes in stronger fog. The experiment modified one browser
tab. It did not alter the game, its deployment or the Graphics packages.

On production code at 91acffd, Debug and Release each passed 1,329 unit tests and 76 required GPU tests.
The 166 focused packet, allocation and category checks, 42 sample checks and all 18 visual scenarios in each
browser host passed. The optional RenderDoc capture was skipped. The A51 exercised the prototype separately.


## Consecutive-frame follow-up

The same Galaxy A51, deployed game revision and world instant were used for six sequences.
Each sequence compared the full- and half-resolution outputs of 16 consecutive rendered frames.
The harness verified the output frame indices and the dimensions of every pair. The prepared camera
conditions used zero, two or seven horizontal CSS pixels of drag input per rendered frame.
The second run multiplied the fog extinction coefficient by four in both shaders, keeping the lighting,
depth and full-resolution output shared within each pair. This is a shader stress test, not a weather preset.

A stable reference pixel changed by at most one level in every RGB channel between adjacent frames.
An extra jump is a stable reference pixel whose half-resolution result changed by more than eight levels
in any RGB channel. Counts are pixel transitions, so one location can contribute in multiple frames.
The spatial p99 column reports the largest same-frame 99th percentile among the 16 pairs.

| Density | Drag (CSS px/frame) | Stable pixel transitions | Extra jumps (>8) | Largest change on a stable pixel | Spatial p99 |
|---|---:|---:|---:|---:|---:|
| 1× | 0 | 18,488,420 | 0 | 7 | 5 |
| 1× | 2 | 9,567,457 | 1 | 9 | 5 |
| 1× | 7 | 3,281,212 | 0 | 5 | 1 |
| 4× | 0 | 19,041,458 | 55 | 14 | 12 |
| 4× | 2 | 7,526,387 | 180 | 25 | 14 |
| 4× | 7 | 3,585,731 | 144 | 15 | 3 |

At normal density there was one extra jump across the three sequences. At fourfold density, 237 of the 379
extra jumps occurred on reference edges (at least 12 levels of contrast to the adjacent pixel on the left
or above). In the denser slow pan, a reference-stable pixel changed by up to 25 levels. In the faster pan,
the largest same-frame difference reached 75 levels. Most pixels followed the reference closely, with localized
deviations concentrated along high-contrast edges. The camera orientations and visible content progressed through each run, so the
table does not isolate drag speed as the cause of the differences.

Keep this implementation experimental. A focused next comparison would retain half-resolution fog on smooth
surfaces and evaluate the original ray at pixels where the half-resolution neighbors cannot represent the
full-resolution depth. Compare edge jumps, worst spatial error, and the extra GPU time on these same camera paths.
Six short instrumented sequences on one phone quantify image changes; they do not measure perceived flicker at
interactive frame rates. This follow-up used the same production code as the previous checkpoint.

The follow-up validation on 5507208 passed 1,329 unit and 76 GPU tests in each of Debug and Release,
166 focused checks, 42 sample tests, and all 18 visual scenarios in each browser host. The optional
RenderDoc capture was skipped. The device stay-on setting returned to zero and the CDP forward was removed.

## Recomputing the full ray at depth discontinuities

On the [deployed game revision used for this comparison](https://github.com/sufficit/sufficit-game-ultima/commit/577747db455042e90073bf3fe3c6940e9d6ac725),
the experimental compositor checked each half-resolution neighbor with positive bilinear weight against the
full-resolution center depth. If any absolute view-depth difference exceeded `max(0.025 × centerDepth, 0.001)`,
the compositor evaluated the original 32-step ray at the full-resolution pixel, including its jitter.
Otherwise it returned the same depth-weighted interpolation as the earlier prototype.

For quality measurements, the A51 produced three outputs from identical inputs on each frame: the full reference,
the half-resolution baseline, and the selective recomputation. The two candidates shared a single half-resolution
fog texture. Consecutive frame indices and dimensions were checked. The camera paths and stable-pixel threshold
followed the preceding experiment. The comparison is paired within this run; it does not depend on matching pixels
or camera poses to a previous deployment.

Performance was measured separately with a fixed camera, in full/half/selective/selective/half/full order for
each density. Each block had a three-second settling period, discarded two further timing samples, and retained
eight GPU-timed frames. Output timing includes the prepass and composition where applicable.

| Density | Mode | Output, two block medians (ms) | Total GPU, two block medians (ms) |
|---|---|---:|---:|
| 1× | Reference | 746.55, 746.82 | 861.31, 839.65 |
| 1× | Half | 224.30, 224.03 | 317.92, 317.62 |
| 1× | Edge | 273.71, 272.56 | 367.76, 365.92 |
| 4× | Reference | 665.29, 744.62 | 741.24, 837.19 |
| 4× | Half | 221.90, 221.51 | 314.83, 315.56 |
| 4× | Edge | 244.51, 244.61 | 337.71, 337.84 |

| Density | Drag (CSS px/frame) | Stable transitions | Jumps >8, half → selective | Worst stable change, half → selective | Worst spatial error, half → selective |
|---|---:|---:|---:|---:|---:|
| 1× | 0 | 19,033,713 | 0 → 0 | 7 → 8 | 13 → 9 |
| 1× | 2 | 9,567,337 | 1 → 1 | 9 → 9 | 14 → 9 |
| 1× | 7 | 3,291,356 | 0 → 0 | 5 → 4 | 28 → 28 |
| 4× | 0 | 19,049,293 | 49 → 369 | 12 → 14 | 24 → 15 |
| 4× | 2 | 7,526,386 | 178 → 774 | 25 → 18 | 25 → 18 |
| 4× | 7 | 3,583,917 | 142 → 2 | 15 → 11 | 75 → 75 |

Across the three dense-fog sequences, selective recomputation changed the total number of extra jumps
from 369 to 1,145. During the faster drag it reduced them from 142 to 2, but with the camera still or
turning slowly the extra jumps increased. The worst same-frame error of 75 in dense fog remained present
in the faster drag. At normal density the aggregate was 1 with interpolation and 1 with selective
recomputation. Each condition has 48 frames and 45 consecutive-frame transitions. Camera content varies along
the path, so these data do not isolate speed from scene composition.

**Decision:** retain the existing full-resolution production fog. A hard depth threshold increased GPU time
relative to simple interpolation and failed to reduce temporal errors consistently. Switching between
the jittered full ray and an interpolated sample is a plausible cause. The capture did not track the branch
taken at each pixel. The measurements do not establish subjective flicker at interactive frame rates.

The production base at d3e3f2a passed 1,329 unit tests and 76 required GPU tests in both Debug and Release,
166 focused checks, 42 sample tests and 18 visual scenarios in each of the main and worker hosts. The optional
RenderDoc capture was skipped. Chrome on SwiftShader compiled the four prototype modules for standard and
scaled outputs with single-sampled and multisampled depth. On-device image comparisons used matched HDR
and canvas dimensions. This experiment changed one browser tab and documentation.
