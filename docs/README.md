# Documentation

Index of the Sufficit.Graphics documents. Start with the [README](../README.md) for usage and
[AGENTS.md](../AGENTS.md) for the rules of the repository.

## Plan

- [PLAN-GRAPHICS.md](PLAN-GRAPHICS.md): goal and scope, packages, architecture summary, every decision, and what is
  pending (the Khronos listing, remaining Ultima integrations, the backlog of known limitations, upstream issues).

## Activities

Completed work, with its evidence, validations and delivery references (commits, CI runs, NuGet versions).

Foundations and formats

- [Foundations, formats and the native executor](activities/202611301355-foundations-and-formats.md) (C1 to C14, C16,
  C17)

Renderer and fidelity

- [Khronos generator refresh for contributor review](activities/202612022018-khronos-generator-refresh.md)
- [Renderer roadmap and fidelity](activities/202611301301-renderer-roadmap-and-fidelity.md) (C15a to C15l, R1 to R7)
- [Selective full-resolution fog for narrow spotlights](activities/202612031236-hybrid-spot-fog.md)
- [Concentrating fog depth slices around a spotlight](activities/202612031214-fog-radial-spacing.md)
- [Isolating brightness jumps during a camera orbit](activities/202612031145-fog-shadow-isolation.md)
- [Froxel fog prototype on the Galaxy A51](activities/202612022323-froxel-fog-on-a51.md)
- [Applied render scale events](activities/202612022259-applied-render-scale-events.md)
- [Telemetry, configurator, viewer gaps](activities/202611301342-telemetry-configurator-viewer-gaps.md) (C18 to C20)

Scope and evaluation

- [Market evaluation and follow-up work](activities/202611301442-market-evaluation.md) (M1 to M14, scores, findings,
  scope decision, real-GPU measurements)

Performance

- [Fog of point lights integrated per light](activities/202612240305-fog-point-lights.md)
- [Dynamic resolution holds the display's refresh](activities/202612240306-hold-display-refresh.md)
- [Closed-form fog where the lighting is constant](activities/202612232352-closed-form-fog.md)
- [Dynamic resolution for output-bound frames](activities/202612232327-output-bound-dynamic-resolution.md)
- [Material core map specialization](activities/202612041328-core-map-specialization.md)

- [Full-resolution fog sampling on the Galaxy A51](activities/202612022244-full-resolution-fog-steps.md)
- [Half-resolution fog on the Galaxy A51](activities/202612022220-half-resolution-fog-on-a51.md)
- [Ultima output pass on the Galaxy A51](activities/202612022012-ultima-output-on-galaxy-a51.md)
- [Mobile GPU performance](activities/202612010100-mobile-performance.md) (C21 to C26)
- [Moving sunlight in the A51 forest](activities/202612021643-moving-sun-on-a51.md)
- [Forest rendering on the Galaxy A51 and static shadow redraws](activities/202612021454-worker-and-shadow-measurements.md)

Features driven by Ultima's renderer

- [Sky, crowds, vegetation and terrain](activities/202612011039-sky-crowds-vegetation-terrain.md) (C27 to C31)
- [Animated shadows, moving sun, readback and shapes](activities/202612020218-shadows-sun-readback-shapes.md) (C32 to
  C34)
- [Worker hosting](activities/202612021321-worker-hosting.md) (checkpoints 1 to 5)
- [Foliage response](activities/202611292153-foliage-response.md) (`Sufficit.Graphics.Effects.FoliageResponse`)

## Research

- [RESEARCH-SIMILAR-PROJECTS.md](RESEARCH-SIMILAR-PROJECTS.md): .NET and web 3D libraries that overlap with this one.
- [RESEARCH-RENDERER-COMPARISON.md](RESEARCH-RENDERER-COMPARISON.md): renderer comparison, roadmap R1 to R7 and the
  telemetry opportunities T1 to T13.

## Results

- [FIDELITY-RESULTS.md](FIDELITY-RESULTS.md): Khronos glTF Render Fidelity scores against Blender Cycles.

## Examples

- [examples/GAME-INTEGRATION.md](examples/GAME-INTEGRATION.md): notes for games built on the library (raw textures,
  readback, shapes, bump maps, light units, rendering in a worker).
- [examples/TELEMETRY-AND-DEBUGGING.md](examples/TELEMETRY-AND-DEBUGGING.md): statistics, diagnostics, debug views and
  captures.

## Upstream notes

- [upstream/webgpusharp-uncaptured-error.md](upstream/webgpusharp-uncaptured-error.md): WebGPUSharp issues #2 and #3.

## Tests

- [tests/README.md](../tests/README.md): test tiers, environment variables, coverage and how to add a test.
