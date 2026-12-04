# Material core map specialization

Integrate the measured Ultima optimization into the shared C# material
pipeline key. Preserve layered terrain, reflection behavior, and live
texture edits. Validate the published renderer in the browser and native
executors before reporting delivery.

1. Done. Implement core map feature bits and shader guards.
2. Done. Verify live material edits, terrain and renderer parity.
3. In progress. Push main, verify the package release, and archive the work.

Next action: push the validated change and verify the CI package release.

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
