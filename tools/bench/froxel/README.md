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
the remaining planes sit at quadratic radial distances up to `far` metres. The output samples that
volume with trilinear filtering at the visible surface depth. Geometry beyond the volume uses the
32-step reference. Sky rays end at 150 metres in the renderer. Each frame rebuilds the grid; there
is no history. The compute and composite passes both contribute to the existing output timing category.

Keep HDR and canvas dimensions constant during each comparison. Allow warm-up after switching modes;
collect whole-frame GPU timestamps, and compare the same frame against the 32-step image using the
same density. A static camera measures spatial error; moving the camera and moving a light reveal
changes across frames. Run the experiment against the application build with matching output bindings.

The [Galaxy A51 experiment](../../../docs/activities/202612022323-froxel-fog-on-a51.md) records the
timing protocol, beam masks and image comparisons for 64 and 128 slices.
