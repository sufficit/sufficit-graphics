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
