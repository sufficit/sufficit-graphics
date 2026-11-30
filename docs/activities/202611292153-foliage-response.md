# Reusable foliage response calculations

## Investigation

Ultima's asset preview derived leaf movement and rain contacts from its
loaded geometry. Other visualizations can reuse those calculations with
their own scene timing, animation, and rendering budgets.

## Changes

Sufficit.Graphics.Effects.FoliageResponse builds two pose displacements
from connected leaf cards, samples rain contacts while respecting shelter,
and advances surface wetness using caller-provided rates.

## Validation and delivery

The Release solution suite passed 496 tests locally. The 53 existing
sample or native-adapter checks skipped locally. The Windows, macOS, and
Linux jobs passed in CI. The downloaded NuGet package contains all three
APIs. [CI and publication](https://github.com/sufficit/sufficit-graphics/actions/runs/46330704270).
[NuGet package](https://www.nuget.org/packages/Sufficit.Graphics/1.0.60).
