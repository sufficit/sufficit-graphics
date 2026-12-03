# Full-resolution fog sampling

The browser and native renderers accept 8, 16 or 32 samples per volumetric fog ray. C# specializes the output
WGSL at renderer creation. Only the sample count changes. The integration still spans the whole ray and the
output uses the normal canvas resolution. Desktop and mobile both default to 32.

Use `WebGpuViewOptions.FogSteps` for a browser renderer, `WebGpuViewOptions.Mobile.FogSteps` for a
mobile-specific override, or `NativeRendererOptions.FogSteps` for a native renderer. An unspecified mobile
override inherits the browser setting. The viewer query `?demo=night&fogsteps=16` works in the page and in
the rendering worker. `renderer.Quality.FogSteps` reports the applied value. Captures with reduced steps
record the value in format version 4. Default captures keep version 3, and version 2 and 3 files replay with 32.

## Shadowed beam

The native Vulkan test used a side view of a narrow 3,200 cd spot, with inner and outer half-angles of 0.08 and
0.18 radians and a 12 cm bar partially blocking it. At 512 × 384 on AMD RDNA 2, two reference renders at
32 steps matched byte for byte. A control render suppressing only the local light's fog contribution identified
pixels in the beam. A second control suppressing only volumetric shadow visibility identified shadowed pixels.
Each mask used a minimum change of eight RGB levels against the 32-step reference. The masks can overlap.

| Extinction | Beam pixels | Mean largest-channel error at 16 steps | At 8 steps |
|---|---:|---:|---:|
| 0.00719 | 9,462 | 14.68 | 28.86 |
| 0.02876 | 11,628 | 27.38 | 57.15 |

In the dense shadow mask, 3,434 of 4,664 pixels differed from the reference by more than eight levels at
16 steps. At 8 steps, 4,341 differed. All six density and step count combinations rendered through the public
native option matched the corresponding experimental shader outputs byte for byte. This is a stress case
for narrow shafts seen from the side. Its errors do not estimate the error across an outdoor game frame.

![Side-by-side detail of the shadowed spotlight at 32, 16 and 8 steps](../images/fog-steps-shadowed-beam.png)

## Galaxy A51

The Ultima Graphics route ran in a single instrumented Chrome tab. The output and HDR targets were both
822 × 1554. A fixed camera and world instant were used for the GPU measurements. In each density run the
shader variants ran in 32/16/8/8/16/32 order. After three seconds of settling and two discarded timings,
each block contributed eight GPU timestamp samples. The table gives both block medians for total GPU time.
A Pages deployment overlapped the experiment. Each density was loaded in its own tab session, and comparisons between step counts use the same loaded game within that density. For image measurements, all three outputs used identical inputs within each frame. For each density, three
16-frame sequences covered a static camera, a slow drag and a faster drag. The spatial error is the maximum
8-bit channel difference at each pixel. The p99 column takes the worst frame's 99th percentile across the
three sequences. An extra jump is a change greater than eight levels where the reference changed by at most one.

| Extinction | Steps | Total GPU block medians (ms) | Worst frame p99 | Extra jumps across 45 transitions |
|---|---:|---|---:|---:|
| 0.00719 | 32 | 857.74, 840.20 | 0 | 0 |
| 0.00719 | 16 | 495.65, 495.39 | 4 | 0 |
| 0.00719 | 8 | 317.82, 318.01 | 11 | 0 |
| 0.02876 | 32 | 837.88, 839.06 | 0 | 0 |
| 0.02876 | 16 | 492.27, 492.57 | 11 | 1 |
| 0.02876 | 8 | 315.13, 314.64 | 26 | 52 |

The reduced settings are opt-in. Start with 16 when measuring a GPU-bound consumer, and keep 32 for scenes
where thin, shadowed light shafts matter. Eight steps trades additional detail for speed. Neither reduced
setting reached a 33 ms GPU frame budget on this phone in this scene. Replaying variants and reading back
images slowed the quality run, so its temporal counts do not establish perceived flicker at interactive rates.

## Validation

Debug and Release each passed 1,333 unit checks and 78 required GPU checks. The optional RenderDoc capture
was skipped. The 166 packet, allocation and category checks, 42 sample checks and all 18 visual scenarios
in each browser host passed. A separate browser smoke test rendered the night scene at 16 steps on the
main thread and 8 in the worker and verified each active step count in the viewer status. Lower-step native
captures replayed pixel for pixel, including after an unrelated shader override.
All ten packages built locally. A separate consumer restored the native package and verified the public option and the generated 16-step WGSL.
