# Fog of point lights integrated per light

## Investigation

The [closed-form fog](202612232352-closed-form-fog.md) did not lower the output pass in Ultima: 16.3 ms before and
17.0 ms after on an Intel gen-9 GPU, both drawn at 0.6. On a GTX 1050 Ti the pass took 12.0 of 18.0 ms, drawn at 0.9.
The garden has 13 lit lanterns with a 7 m reach. In a simulation of 2400 view rays there, 99% met at least one lantern
(3.9 on average), so nearly every pixel still marched.

## Changes

- Where every local light that reaches the ray is a point light without a shadow map, the output pass integrates each
  light on its own: four Gauss points spread by the angle seen from the light, evaluated together as one vector.
- Rays that meet a spot light or a shadowed point light, scenes with cascade shadows and scenes with more than 32 local
  lights still march.

## Validation

Simulated on 800 rays of that garden at anisotropy 0.55, the RMS error against a fine integral is 0.29, against 0.66
for 8 marching steps and 0.46 for 32. `NativeFogLightTests` compares the rendered images in CI on a software adapter.
The gain on a real GPU is not measured yet.

CI run 142 (commit `03596ac`) passed the unit, sample and GPU jobs on Linux and the GPU job on Windows. The macOS jobs,
which do not gate, were cancelled at their time limit. nuget.org accepted `Sufficit.Graphics.WebGpu` 1.0.142 at
03:28 UTC but still did not serve it at 04:03 UTC, while the packages Ultima also uses were available. The next
version carries the same code.
