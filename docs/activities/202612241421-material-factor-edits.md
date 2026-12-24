# Material colour edits no longer rebuild the frame

## Problem

Any material edit rebuilt the part table and invalidated every shadow map layer. An effect that fades by changing the
alpha of its material paid that cost on every step.

## Change

`GpuResources.RefreshMaterials` still uploads every edited material, but asks for a rebuild only when the edit goes beyond
the shading factors (base colour, emissive, metallic, roughness). Cut-out and transmissive materials always rebuild,
because their alpha or colour changes the shadow.

## Validation

Native benchmark of `FrameBuilder.Build`, forest of 2000, 40 frames per mode, median over repeated runs:

| Frame | Before | After |
|---|---|---|
| Still | 2.2-2.5 ms | 2.4-2.6 ms |
| Colour edited every frame | 10-18 ms | 2.2-2.6 ms |

Shadow draws over the 40 edited frames went from 240 to 0. `AColourEditKeepsTheShadowMapsUnlessTheyDependOnIt` covers the
opaque, blended, cut-out and transmissive cases; it was not run locally (memory limit) and depends on CI.
Not measured in the browser or on a real GPU.
