# Isolating the source of brightness jumps during a camera orbit

The [froxel fog benchmark](202612022323-froxel-fog-on-a51.md#motion) found that an 8-pixel tile and
128 depth slices reproduced a static spotlight more accurately on average than a 16-step ray march,
yet produced more abrupt brightness changes when the camera orbited. This experiment tests the
contribution of volumetric shadow visibility separately from the cone's lighting and attenuation.

## Paired controls

The 512 × 384 Chrome/SwiftShader scene uses a 3,200 cd spotlight with inner and outer cone angles
of 0.08 and 0.18 radians, a 14-unit range, and a 0.12-unit-wide bar partially occluding the light.
The spotlight stays fixed. Five camera poses spaced 0.015 radians apart produce four transitions.
For each pose the harness renders the same scene inputs with local-light shadow visibility either
sampled normally or forced to one **in the fog calculation only**. Surface shading, the shadow map,
light position, spot cone, geometry, fog density and camera are shared within each pair.

Each condition uses its own 256-step reference. At a pixel, a false jump means the largest absolute
8-bit RGB channel change exceeds eight levels in the candidate while every reference channel changes
by at most one. Counts sum pixel transitions over the four camera movements. They do not describe
wall-clock flicker duration. Shadow influence is the region where toggling visibility changes the
256-step reference by at least eight levels in any channel at either end of a transition.

## What changes when volumetric shadowing is disabled?

The original low-density result reproduced exactly: 4,677 false jumps for the grid and 195 for the
16-step ray march. Removing the fog shadow reduced those counts to 3,230 and 65 respectively.
All 3,230 grid jumps in the unshadowed control also occurred at the same pixel and transition with
shadowing enabled. Requiring the reference to stay stable in both conditions gave 4,638 and 3,230 grid
jumps, so the difference is not just a change in the eligible pixels. Most of the grid's instability
persists in the illuminated cone. The occluder adds a second contribution.

![First orbit transition highlighting false grid jumps in pink, with and without volumetric shadowing](../images/froxel-fog-shadow-isolation.png)

The image shows the first transition at extinction 0.00719. The overlay marks the affected locations
on each condition's 256-step reference. Even a one-level threshold for shadow influence includes only
1,107 of the 4,677 shadowed grid jumps over all four transitions. At that threshold the one-pixel contour
contains 194. A reference mask identifies a visible shadow difference, not every location where an
undersampled grid might place a shadow incorrectly.

A second low-density control suppressed only the local light's contribution to the fog for both
the grid and the 256-step reference. All 786,432 pixel transitions were stable in that reference.
Both the 16-step path and the grid recorded zero false jumps. Taken together, the controls isolate
the dominant contribution to sampling the local spotlight in this scene. They do not distinguish
the angular falloff of the cone from distance attenuation within it.

## Sampling inside the volume

With the tile size and 128 depth slices fixed, the compute pass subdivided each radial interval
into equal segments, integrated at each midpoint, and wrote the cumulative result at the same depth
boundaries. This changes the samples per ray while keeping texture storage and trilinear lookup fixed.
One additional run halved the tile width at four substeps to test the effect of finer XY resolution.

| Path | Low density jumps (shadow on / off) | Dense fog jumps (shadow on / off) | Static beam mean error at low density |
|---|---:|---:|---:|
| Full-resolution 16 steps | 195 / 65 | 528 / 118 | 7.58 |
| 8 px tile, 1 midpoint | 4,677 / 3,230 | 11,278 / 3,908 | 4.21 |
| 8 px tile, 4 midpoints | 920 / 920 | 1,334 / 1,275 | 0.98 |
| 8 px tile, 8 midpoints | 367 / 367 | 491 / 491 | 0.80 |
| 4 px tile, 4 midpoints | 565 / 565 | — | 0.86 |
| 8 px tile, 16 midpoints | 293 / — | — | 0.73 |

A dash indicates an unmeasured condition. Static error is the mean largest-channel difference against
the 256-step shadowed reference in the fixed 32,580-pixel beam mask. Repeating the fixed 32-step frame
produced identical pixel values. The original beam and shadow masks reproduced the earlier pixel counts.

## Decision and validation

Depth sampling explains much of the error. With shadows on, four radial samples per interval removed
about 80% of the low-density grid jumps. Halving tile width at that setting brought the count down
further. Eight radial samples beat the 16-step control in dense fog, but the lowest count in low-density
fog was 293. It missed the preselected limit of 195 even though its static beam error was much lower.
Keep the variants in the [benchmark](../../tools/bench/froxel/README.md). This result did not trigger a
Galaxy A51 timing run. Mobile timings from the earlier one-midpoint experiment apply only to that version.

The benchmark variants compiled on Chrome/SwiftShader with MSAA 1 and 4. Captures used MSAA 1. Debug
and Release each passed 1,343 unit tests and 78 required GPU tests after restoring the native libc++
dependency. The optional RenderDoc capture was skipped. The 167 focused packet, allocation and category
checks, 42 sample tests, and 18 visual scenarios each on the page and worker passed.

Data: [per-transition counts](data/fog-shadow-transitions.csv), [fixed-pose errors](data/fog-shadow-static.csv),
[local-light-off control](data/fog-shadow-local-light-off.csv) and
[shadow-mask threshold sensitivity](data/fog-shadow-sensitivity.csv).
