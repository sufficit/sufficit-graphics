# Ultima output pass on the Galaxy A51

## Investigation

Ultima updated the renderer in its page and terrain worker to 1.0.123
([consumer commit](https://github.com/sufficit/sufficit-game-ultima/commit/798b916a2f80fcd27511749acc779a597311eadf)).
[Pages deployed revision 96190184](https://github.com/sufficit/sufficit-game-ultima/actions/runs/46985572792).
The published executor and host modules from the page and terrain worker matched the NuGet package byte for byte.
On desktop AMD RDNA 2, both paths loaded 25 chunks. The worker reported 675 draws and the page reported 695 during startup.

A Galaxy A51 running Chrome 158 measured the deployed Graphics route with 25 chunks, a fixed world instant, the same
camera and player position, a 411 × 776 CSS viewport and no multiplayer connection. Each block started after 10 seconds
of warm-up and sampled the renderer 12 times, at least 1.1 seconds apart. Android focus and page visibility were checked
throughout the collection. Values below are block medians of the telemetry samples. The GPU timer reports the last
available frame. Two of the 48 samples had no GPU timing.

| Host in visit order | FPS | GPU (ms) | Output (ms) | Opaque (ms) | Draws |
|---|---:|---:|---:|---:|---:|
| Main | 1.42 | 791.09 | 690.82 | 59.97 | 291 |
| Worker | 1.53 | 720.21 | 616.43 | 60.10 | 185 |
| Worker | 1.41 | 715.82 | 617.61 | 60.16 | 295 |
| Main | 1.13 | 733.61 | 635.57 | 60.03 | 227 |

Output dominated in both hosts. Draw counts varied as the scene ran, which limits comparisons between hosts.

## Changing the number of output pixels

A second run used [Ultima 47dd0dd](https://github.com/sufficit/sufficit-game-ultima/commit/47dd0dd)
on the main thread. The CSS viewport stayed at 411 × 777; the canvas backing dimensions were checked for every sample. This run did not pin the internal HDR target.

| Canvas in visit order | Pixels | Output (ms) | GPU (ms) | FPS |
|---|---:|---:|---:|---:|
| 822 × 1554 | 1,277,388 | 632.88 | 731.32 | 1.16 |
| 411 × 777 | 319,347 | 158.20 | 194.22 | 5.00 |
| 411 × 777 | 319,347 | 156.83 | 193.23 | 5.00 |
| 822 × 1554 | 1,277,388 | 642.06 | 717.95 | 1.57 |

Quartering the canvas area reduced output time to about one quarter in both visit orders. The lower resolution
also changes image detail. Applications can cap the canvas through `WebGpuViewOptions.MaxPixelRatio` (or `MobileQuality.MaxPixelRatio`
when using a mobile profile), or configure `DynamicResolution.MinPixelRatio` for adaptive canvas sizing. The final pass always covers the canvas even when
the scene renders to a smaller internal target.

## Isolating fog and evaluating the shadow filter

The clear-weather scene used fog density 0.00719, no rain or wetness, and active shadows. A diagnostic shader
skipped only the final pass's fog integration. The comparison held the canvas and HDR target at 822 × 1554 and
retained all other passes. With fog bypassed, the median output cost was about 6 ms in each of two blocks.
This control changes the image and was used only to attribute the cost.

The output shader normally marches 32 points along a ray. At each point, a directional shadow cascade can
require nine filtered comparisons. One prototype grouped adjacent comparison weights in four bilinear lookups,
with a fallback to the original kernel when the requested sample spacing differed from one physical texel.
On native AMD RDNA 2, the median cost fell from 9.57 to 7.86 ms in a fixed 640 × 440 forest. Only nine of
281,600 output pixels changed, each by at most one RGB level in 255. On the Galaxy A51, both prototype blocks
took longer than the original. The nine-lookup cascade kernel remains the production path.

| Shader at 822 × 1554 | Earlier output median (ms) | Later output median (ms) |
|---|---:|---:|
| Original | 614.07 | 620.63 |
| Skip fog integration (diagnostic) | 5.90 | 5.90 |
| Four filtered shadow lookups | 753.11 | 995.36 |
| Four filtered lookups plus directional terms once per ray | 619.77 | 621.90 |

The final original block used the archived Pages artifact of the same revision after a concurrent deployment.

## Directional scattering

The [selected shader](https://github.com/sufficit/sufficit-graphics/commit/b632d6f) keeps all 32 integration steps and all nine directional-shadow comparisons. Each directional
light's direction, incident radiance and phase are constant along a view ray. The shader computes those terms once
per ray. Each sample still evaluates its height density, the shadowed sun's visibility and the local lights at its
position. The same WGSL runs on the browser and native executors.

The A51 compared that change alone on [Ultima 7a73867](https://github.com/sufficit/sufficit-game-ultima/commit/7a73867)
in four 12-sample blocks. Canvas and HDR dimensions were both fixed at 822 × 1554.

| Shader in visit order | Output (ms) | Total GPU (ms) | FPS |
|---|---:|---:|---:|
| Original | 628.65 | 714.97 | 1.52 |
| Directional terms once per ray | 505.15 | 600.80 | 1.60 |
| Directional terms once per ray | 500.20 | 595.59 | 1.60 |
| Original | 780.63 | 867.30 | 1.24 |

Both changed blocks finished below either reference block. The two reference medians differed by 152 ms, limiting
the precision of a single percentage. On desktop AMD RDNA 2 the original was 9.57 ms in both blocks; moving just
the directional terms out of the loop yielded 9.31 and 9.24 ms. A native regression compares the new shader
against the per-step implementation with two directional lights, a local light and both shadow settings.

On Mali, each of three real game frames was replayed through the output variants using the same HDR, depth,
shadows and uniforms within one command encoder. The selected shader matched all 319,347 RGBA pixels of each
411 × 777 reference frame byte for byte. Disabling fog changed 319,273 pixels in every frame, with a maximum
difference of 16 levels. A separate sampler experiment covered 66,049 UV positions including texture edges.
The grouped versus original lookup had a maximum absolute visibility difference of 0.00342 on this adapter.

## Native timestamp lifetime

In [the native readback fix](https://github.com/sufficit/sufficit-graphics/commit/c74b97e), busy timestamp buffers are released by their callbacks.
During the GPU suite, disposing the native renderer could call `Buffer.Destroy` on a timestamp readback while
WebGPUSharp's event thread still held the mapped range. The failure occurred in the label test when it shut down an
otherwise working renderer. The executor now synchronizes the read, unmap and shutdown of its timing buffers.
If a map is outstanding, its callback releases that buffer when notified, including on failure or device loss.
Shutdown does not wait for a pending map notification. Eight independent Release runs passed the original label test.

## Validation

Debug and Release each passed 1,329 unit checks and 76 native GPU checks with an adapter required.
The optional RenderDoc capture was skipped. The packet goldens, frame-allocation and test-category selection passed
(166 checks), as did 42 non-Blender, non-GPU sample checks. The viewer matched all 18 visual scenarios in both hosts.
Pixel readback, region cropping, linear-scene readback and in-place texture updates also passed. The local viewer used
the IL interpreter, so its browser readback probe reports allocation samples without enforcing the AOT threshold.

[Pages run 120](https://github.com/sufficit/sufficit-graphics/actions/runs/46995876187) published the AOT viewer
after the main-thread and worker visual checks and the AOT readback checks passed. The live viewer's WebGPU assembly and
native WASM matched the CI artifact byte for byte. Chrome on AMD RDNA 2 drew the night scene in both hosts, with
40 draws and 59 instances. These deployment checks used the library viewer. The Ultima performance experiment used
a tab-local shader replacement in the published game.

[CI 124](https://github.com/sufficit/sufficit-graphics/actions/runs/46995876140) passed every job, including native GPU
tests on Linux, macOS and Windows. NuGet accepted all ten packages at version 1.0.124. The public feed still listed
1.0.123 during the 2026-12-02 publishing incident. The [release artifact](https://github.com/sufficit/sufficit-graphics/actions/runs/46995876140/artifacts/15668375925)
contains the submitted packages. The package smoke test restored the artifact in a separate consumer and verified the
updated output shader for sample counts one and four.

At 01:03 UTC on 2026-12-03, the public NuGet version index listed 1.0.124 for all ten packages. Each package
downloaded successfully from nuget.org. Every ZIP entry passed its CRC check, and every nuspec declared the expected
package ID and version. [NuGet release](https://www.nuget.org/packages/Sufficit.Graphics/1.0.124)
