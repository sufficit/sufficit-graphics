# Material core map specialization

## Investigation

The [Ultima profile](https://github.com/sufficit/sufficit-game-ultima/blob/3b8885b/docs/activities/202612041301-inactive-texture-profile.md)
isolated the unused core reads and verified image parity before this integration.

## Changes

Use material pipeline bits to select the five core texture reads.
Compute them from the same populated texture check used by the
uniform. Keep the terrain layer sample paths and preserve old
capture keys, which do not declare core map specialization.
The shader uses uniform control flow for texture derivatives
and shares its pipeline feature bits across both executors.

## Validation and delivery

- 1,344 unit tests passed in each of Debug and Release. All 69
  packet golden frames matched in 16 scenarios.
- 73 native GPU tests passed, including layered terrain, live map
  changes, and a capture recorded with a pre-specialization key.
- The AOT viewer's browser readback passed on the main thread,
  the OffscreenCanvas host channel, and the dedicated worker.
  Each removed and reattached a core map on a live material.
  Layered terrain matched its visual golden on both the main
  thread and the worker.
- Local Release solution packing passed. Chrome 158 on this host
  returned no adapter with default GPU flags, on both Wayland
  and X11. The visual acceptance used SwiftShader.
- 14 targeted tests also passed with the lavapipe software adapter.
  The Ultima AOT worker built against the locally packed library,
  created the Graphics scene on AMD WebGPU and processed 1.37 m
  of player movement using the normal game input path. The local
  dependency override was removed after the smoke test.
- The [implementation commit](https://github.com/sufficit/sufficit-graphics/commit/4965bbc966a50347729c8ee679241e8fbad3deaa)
  passed the [CI publication job](https://github.com/sufficit/sufficit-graphics/actions/runs/47373130723).
  The publicly downloadable [WebGPU package](https://www.nuget.org/packages/Sufficit.Graphics.WebGpu/1.0.132)
  and the Native, core, glTF and Physics packages all contain
  version 1.0.132 and the same source commit in their manifests.
  Both Ultima entry projects restored the published packages
  using an isolated dependency override and a fresh HTTP cache.
