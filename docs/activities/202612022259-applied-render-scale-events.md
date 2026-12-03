# Applied render scale events

The renderer reports the physical dimensions it used for the scene and final output, together with the
effective output pixel ratio. Applications can size an overlay or diagnose adaptive resolution without
polling statistics. See the [Blazor and worker usage notes](../examples/TELEMETRY-AND-DEBUGGING.md#applied-render-scale).

The browser executor compares the actual HDR texture and canvas after frame submission and calls .NET only
when the state changes. The native executor reads the dimensions of its allocated targets after render or
presentation. Both use the same C# event tracker, including replay to late subscribers. The worker host
must forward changes to CSS size or device pixel ratio for the worker to observe them.

## Verification

- On Chrome with SwiftShader, an instrumented Blazor view and a worker renderer each reported exactly
  Initial 600×450, Resize 690×540 and Resize 600×450 at an effective density of 1.5. Stable frames between
  those changes produced no extra events.
- Under adaptive resolution both hosts reported DynamicResolution at 525×394 while preserving the
  600×450 canvas and density of 1.5.
- Unit coverage exercises density-only changes, duplicate reports, late subscription and unsubscription.
  A native GPU test covers full and half resolution, return to full resolution and output resize.
- Debug and Release each passed 1,342 unit checks and 78 required GPU checks. The optional RenderDoc
  capture was skipped. On the first Debug run the culling test saw no timestamp result after two frames.
  Both the isolated test and the full Debug GPU rerun passed.
- All 167 packet, allocation and category checks and 42 sample checks passed. The managed steady-frame
  allocation test measured zero bytes per frame with a scale subscriber attached. Browser readback passed
  in both hosts; the interpreted browser build's allocation readings were informational.
- All 18 visual regression scenarios passed on the page and all 18 passed in the worker.
