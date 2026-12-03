# Concentrating fog depth slices around a spotlight

The [shadow isolation experiment](202612031145-fog-shadow-isolation.md) traced the brightness jumps
in a camera orbit to the spotlight's contribution to fog. Sixteen midpoint evaluations per interval
on the original quadratic depth grid reduced the count to 293. The full-resolution 16-step control
recorded 195. This follow-up keeps the camera path and volume range and changes the distribution of
the stored depth planes.

## Experiment

The benchmark's optional radial band is specified in distance along the camera ray. With 128 intervals
and a band of 6 to 16 units, 16 intervals cover the first 6 units, 80 cover the selected 10 units, and
32 cover the remaining 134 units. Inside the band the boundary spacing is 0.125 units, compared to about
0.6 units at a distance of 10 on the quadratic grid. Beyond the band the spacing increases to 4.1875
units. The compute shader builds the cumulative volume at these boundaries and the compositor uses the
inverse mapping to sample it. The band is fixed for the run. The benchmark does not track lights or
choose the band automatically.

The shadowed spotlight, thin occluding bar, image size (512 × 384), low-density fog (0.00719),
five orbit poses and 256-step reference follow the previous experiment. A false jump is a change of
more than eight levels in any 8-bit RGB channel where the same reference pixel changes by at most one
level in every channel. The count covers four pose transitions. The second criterion is fixed-pose mean
largest-channel error within the illuminated beam, against the same 256-step reference. A mobile timing
run requires at most 195 jumps and lower static beam error than the 16-step control.

## Desktop quality

| Distribution | Tile width | Midpoints per interval | Static beam mean error | False jumps in orbit |
|---|---:|---:|---:|---:|
| Full-resolution 16-step control | — | — | 7.577 | 195 |
| Quadratic | 8 | 16 | 0.729 | 293 |
| Band 6–16 | 8 | 1 | 0.953 | 842 |
| Band 6–16 | 8 | 4 | 0.722 | 248 |
| Band 6–16 | 8 | 8 | 0.711 | 356 |
| Band 6–16 | 8 | 16 | 0.711 | 347 |
| Band 6–16 | 6 | 4 | 0.632 | 200 |
| Band 6–16 | 4 | 1 | 0.776 | 373 |
| Quadratic | 4 | 4 | 0.860 | 565 |
| Band 6–16 | 4 | 4 | 0.523 | 99 |
| Band 25–35 | 4 | 4 | 2.107 | 1,605 |

The cleanest comparison holds both tile width and evaluations fixed. The 4-pixel tile at four midpoints
produced 565 jumps with the quadratic mapping, 99 with the 6–16 band and 1,605 when that band was moved
away from the light. The 6-pixel intermediate recorded 200 and missed the preselected threshold.
At extinction 0.02876 the winning variant recorded 244 jumps against the control's 528, with fixed beam
errors of 0.862 and 13.341 levels respectively. The low-density beam mask contained 32,580 pixels and
the dense mask 36,009. The threshold was applied to the complete four-transition count, not an average
of whichever transitions improved.

The forward and inverse GPU mappings were checked at 1,025 positions. The band's distances at its
four boundary coordinates were 0, 6, 16 and 150, with maximum normalized-coordinate round-trip error
under 3 × 10⁻⁸. The default quadratic mapping had maximum error under 6 × 10⁻⁸.

In the moving-spotlight sequence, the 4-pixel band variant recorded zero false jumps at both densities,
compared with 1,927 and 5,304 for the full-resolution 16-step mode. This count only considers pixels
where the reference stayed stable; it cannot establish that every moving highlight was reconstructed
correctly. [Desktop measurements by pose](data/fog-radial-spacing-orbit.csv)

## Galaxy A51

Chrome 158 on ARM Bifrost ran the [deployed Ultima Graphics build](https://github.com/sufficit/sufficit-game-ultima/commit/4af4c2407dff00b83d933a03965f38c9a711c24d)
with 25 chunks and a fixed world instant. The visible tab used 4× MSAA with the HDR and canvas pinned
to 822 × 1554. The planned block order was 16-step control, grid, grid, control, in one game load. Each block allowed
2.2 seconds to settle and discarded three more timestamps before recording 12 frames. Grid output
includes both volume construction and composition; whole-frame GPU time is the sum of all timed passes.
At this resolution the 206 × 389 × 129 RGBA16Float texture alone requires 78.87 MiB.

The first three completed blocks recorded these distributions. P95 uses nearest rank; with 12 samples
it is the highest observation.

| Mode | Frames | Total GPU median / p95 (ms) | Output median / p95 (ms) |
|---|---:|---:|---:|
| Full-resolution 16-step control | 12 | 271.35 / 410.52 | 192.09 / 264.63 |
| 4 px, four midpoints, band 6–16 | 24 | 959.05 / 1,141.37 | 797.93 / 848.36 |

The two grid blocks had medians of 890.27 and 1,018.86 ms. Even the fastest recorded grid frame
(818.22 ms) exceeded the slowest frame of the initial control (410.52 ms). Control times drifted upward
within their block. The phone stopped responding to Chrome DevTools and ADB shell during the final
control, so these data are not a complete bracketed comparison. They establish no cause for the loss
of connectivity. After the host reconnected this device's USB transport, the original JavaScript
session was gone. The previous tab and foreground app were restored, the stay-awake setting was verified
at zero and the test port forward was removed. [Individual GPU timestamps](data/fog-radial-spacing-a51.csv)

## Decision

Keep the radial band in the benchmark. It met the desktop quality threshold with 4-pixel tiles and
four midpoints per interval, but the measured mobile cost rules out that configuration for this scene
and device. The earlier timing gain under 8-pixel tiles and a single midpoint does not carry over to
the finer volume. [Probe usage](../../tools/bench/froxel/README.md)

The benchmark shader compiled on Chrome/SwiftShader with MSAA 1 and 4. Debug and Release each passed
1,343 unit tests and 78 required native GPU tests. The optional RenderDoc capture was skipped. All
167 focused packet, allocation and category checks, 42 sample tests, and 18 visual scenarios in each
browser host passed.
