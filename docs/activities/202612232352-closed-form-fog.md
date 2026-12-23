# Closed-form fog where the lighting is constant

## Investigation

Ultima on an Intel gen-9 GPU, 2026-12-23 23:48 UTC: 36 fps, 27.9 ms of GPU time, 16.3 ms of it in the output pass
(1536x730 CSS pixels, drawn at 0.6, 8 fog steps, no shadows). Across that player's measurements the pass cost about
147 ns per pixel with 32 steps and 36 to 40 ns with 8, so its time follows the fog steps.

## Changes

- Without a cascade shadow, and where no lit local light reaches the view ray, the lighting is constant along the ray.
  The output pass then integrates the height fog in closed form instead of marching it.
- Rays near a local light, scenes with cascade shadows and scenes with more than 32 local lights still march.
- `NativeFogLightTests.ClosedFormFogMatchesTheMarch` compares both paths with uniform fog, height fog and a lantern.

## Validation

The local test run was stopped by the container's memory limit; CI runs the comparison on a software adapter. The gain
on a real GPU is not measured yet.
