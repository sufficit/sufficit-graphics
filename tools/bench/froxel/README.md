# Cumulative fog volume benchmark

Generate the probe from a checkout of the renderer used by the application.

```sh
dotnet run --project tools/bench/froxel -- /path/to/scratch/install.js
```

Evaluate the generated script in DevTools or CDP in the execution context that owns the
WebGPU renderer (the page or the rendering worker). Once the renderer has loaded a foggy scene:

```js
const executor = globalThis.__sufficitGraphicsWebGpu;
const fog = await installFogGrid(executor, { tile: 8, slices: 64, far: 150, densityMultiplier: 1 });
fog.mode("32");   // full-resolution reference
fog.mode("16");   // full-resolution reduced sampling
fog.mode("grid"); // one compute pass, followed by the output pass
console.log(fog.dimensions); // after a grid frame: [columns, rows, boundary planes]
fog.dispose();    // restore the executor and release the volume
```

The probe switches output paths synchronously, preserving the scene, frame packet, shadows, lights,
camera and postprocessing. The two reference modes march the current output shader's rays.
Grid mode computes one ray per screen tile, integrates front to back and stores cumulative RGB
in-scattering and transmittance in an RGBA16F 3D texture. The first plane is clear air at the camera;
the remaining planes use quadratic radial spacing by default, up to `far` metres. The output samples that
volume with trilinear filtering at the visible surface depth. Geometry beyond the volume uses the
32-step reference. Sky rays end at 150 metres in the renderer. Each frame rebuilds the grid; there
is no history. The compute and composite passes both contribute to the existing output timing category.

Keep HDR and canvas dimensions constant during each comparison. Allow warm-up after switching modes;
collect whole-frame GPU timestamps, and compare the same frame against the 32-step image using the
same density. A static camera measures spatial error; moving the camera and moving a light reveal
changes across frames. Run the experiment against the application build with matching output bindings.

The [Galaxy A51 experiment](../../../docs/activities/202612022323-froxel-fog-on-a51.md) records the
timing protocol, beam masks and image comparisons for 64 and 128 slices.

For a shadow ablation, install with `shadowStudy: true`. This adds a 256-step full-resolution
reference and a `-unshadowed` mode for each path (for example `256-unshadowed` and
`grid-unshadowed`). The latter force visibility to one when local lights scatter in the fog.
Surface shadows, directional visibility, light attenuation and cone falloff remain in both conditions.
Compare each candidate against the 256-step reference with the same shadow setting.
Each `-nobeam` control suppresses local-light scattering to identify the beam's footprint and
measure residual image instability with only directional and ambient fog light.

The `gridSubsteps` option accepts 1 (default), 4, 8 or 16. It sets the number of evenly spaced
midpoint samples integrated within each radial slice. All settings write one cumulative value
per slice boundary and use the same texture dimensions and trilinear lookup. Reinstall the probe
between settings after disposing the previous instance.

The [camera-orbit A/B results](../../../docs/activities/202612031145-fog-shadow-isolation.md) include
condition-matched references, per-transition counts and the comparison of radial sampling densities.


Set `radialBand: [6, 16]` to investigate a dense band at those distances from the camera along
each view ray. The mapping is piecewise linear: the first eighth of the depth coordinate spans
the distance to the band, the next five eighths span the band, and the last quarter reaches `far`.
At 128 slices and `far: 150`, this gives 16 intervals of 0.375 metres, 80 of 0.125 metres and
32 of 4.1875 metres. The interval count, texture allocation and number of lighting evaluations
per column stay constant. Composition applies the inverse mapping before sampling the volume.
These distances are fixed relative to the camera. Moving a light or changing the camera's
distance to it can put the beam outside the dense band.

See the [radial spacing experiment](../../../docs/activities/202612031214-fog-radial-spacing.md) for the tested band and camera path.

Set `hybridStudy: true` to add `hybrid` and `hybrid-mask`. The hybrid builds the same
grid as `grid`. For each fogged pixel, it scans the frame's packed local lights and switches
to the shadowed 32-step integrator if the visible ray segment intersects a spotlight with an
outer half-angle of at most 20 degrees. The test uses the spotlight's position, world-space
axis and cone cosine. It clips a finite light at its range along the axis. This conservatively
includes a small region beyond the light's spherical attenuation cutoff at the cone rim.
Unbounded spots use the forward cone. Both modes also select the 32-step integrator for
geometry beyond the grid. On a foggy frame, `hybrid-mask` emits white for these selected
pixels and black for grid samples. Capture it separately from GPU timing runs.

The `hybrid-guard` variant also selects rays near the cone, where trilinear filtering
can pick up light from an adjacent column. It measures the angular footprint of a tile
from the frame's projection and volume dimensions and expands the cone by that footprint
at the farthest relevant distance. For bounded lights this distance is capped by the
camera-to-light distance plus the length from the cone tip to its outer rim. This
conservative world-space bound may select more pixels than a one-tile dilation of the
projected silhouette. Use `hybrid-guard-mask` to measure the actual fallback coverage.

The [selective spotlight experiment](../../../docs/activities/202612031236-hybrid-spot-fog.md)
compares both selection masks against independent pixel captures and measures the guarded
variant on the Galaxy A51 with and without a visible beam.
