# Dynamic resolution for frames bound by the output pass

## Investigation

A player on an Intel gen-9 GPU reported 11.6 fps in Ultima at a 1536x730
page and a pixel ratio of 1.3: 83.8 ms of GPU time, 68.6 ms of it in the
output pass and 14.6 ms in the opaque pass. The output pass runs at the
canvas size. A step down shrank only the scene, gained less than the
required 8%, and was undone before the canvas was ever asked to follow.

## Changes

- A step down that gained nothing while the canvas kept its size is judged
  again with the canvas at that step, against the same time to beat.
- While that pays off, the canvas follows the next steps at once.
- A canvas that does not answer is at its smallest size: the step is undone
  and the canvas is not asked again until the canvas size changes.

## Validation and delivery

- Release unit tests: 1,359 passed, 131 skipped, none failed.
  `RenderScaleOutputBoundTests` covers the output-bound frame. Two
  expectations in `RenderScaleConvergenceTests` now allow for the short
  wait of the first canvas trial.
- A simulation with the reported pass times predicts about 36 fps with the
  automatic resolution. It has not been measured on that GPU.
