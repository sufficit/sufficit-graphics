# Wait for the native culling pass timestamp

The native culling test compares a meadow rendered on the CPU and GPU paths, checks the count of
6,000 GPU-culled grass instances and checks for a timed culling pass on adapters with timestamp queries.
During the [render scale validation](202612022259-applied-render-scale-events.md#verification), the
timing snapshot was still empty after both GPU frames had rendered. The timestamp readback is delivered
on a separate event thread and can finish after the image readback.

The test now checks the latest snapshot until it contains the culling pass or two seconds elapse.
On timeout it reports the last observed pass list. It uses the same rendered frames for the image and
telemetry checks.

## Validation

The culling test passed in ten consecutive Debug runs with a required GPU and in both full GPU suites.
Debug and Release each passed 1,342 unit tests and 78 GPU tests; the optional RenderDoc capture was skipped.
The 167 focused packet, allocation and category checks and 42 sample tests also passed.
All 18 visual regression scenes passed on the main thread and in the worker.
