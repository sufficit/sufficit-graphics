# Dynamic resolution holds the display's refresh

## Problem

Ultima on a GTX 1050 Ti with a 60 Hz display took 18 ms of GPU time per frame at 0.9 scale: just over one refresh, so some
frames stay on screen twice as long. A 60 fps target alone does not fix it: a step down needed the mean 15% over the target
(19.2 ms), and a step up needed a prediction 15% under it, which frames paced by the display never reach.

## Change

`DynamicResolution.HoldRefresh` (default false, so existing behavior is unchanged) treats `TargetFrameTime` as the refresh:

- the pace is the mean of the last 60 frames with missed refreshes counted, and 6% over the target steps down;
- a larger scale is tried when the refresh is held and kept only if it still is; failed tries wait 8 s, doubling up to 2 min;
- a tried scale that loses the refresh within a minute counts as a failed try, which stops oscillation at the limit.

## Validation

`RenderScaleRefreshTests` plus the existing convergence and output-bound tests: 33 passed locally. In the synthetic model
(five minutes at 60 Hz, 1/16 steps) a GPU like the one above settles at 0.8125 and its cost fits the refresh in 96-97% of
frames, with 10 scale changes. A frame bound by the CPU cannot hold the refresh and keeps trying scales.
Not measured on a real GPU.
