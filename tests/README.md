# Tests

One xUnit project, `tests/Sufficit.Graphics.Tests`, plus browser-side tools (`tests/visual`, `tools/fidelity`,
`tools/bench`). Everything is selected by the `Category` trait; a test without one is a pure unit test.

## Tiers

| Tier | Trait | Needs | Without it | CI job |
|---|---|---|---|---|
| Unit | none (also `Benchmark`) | nothing | always runs | `unit`: Linux Debug (with coverage) and Release, Windows and macOS Release |
| GPU | `Category=Gpu` | Dawn's native libraries and a WebGPU adapter | skipped, or failed with `SUFFICIT_GRAPHICS_REQUIRE_GPU=1` | `gpu`: lavapipe (Linux, with coverage), WARP (Windows), Metal (macOS), Debug and Release |
| Samples | `Category=Samples` | files from `tests/samples/fetch-samples.sh`; the parity test needs `SUFFICIT_GRAPHICS_MODELS` | skipped | `samples` (Linux, cached download); the parity test runs in `gpu` |
| Blender | `Category=Blender` | Blender on the `PATH` or in `SUFFICIT_BLENDER` (and the samples) | skipped | none: CI has no Blender |
| Benchmark | `Category=Benchmark` | an idle machine for the timings to mean anything | runs in the unit tier with loose ceilings | `unit` |

A test can carry several traits: `NativeTextureRenderTests` is `Gpu` and `Samples`, `BlenderConversionTests` is
`Blender` and `Samples`. `TestCategoryTests` fails when a test reaches `NativeGpu.Create`, `SampleAssets.Require*` or
`BlenderConverter.TryCreate` (directly or through a helper of its own class) without the matching trait, and when a
class that creates native renderers is not in `GpuCollection` (its tests run one at a time).

Packages are packed and published once the Linux jobs `unit`, `gpu` and `samples` are green. Windows and macOS run in
`unit-other` and `gpu-other`, which the build job does not depend on: their failures (or a cancelled runner) show in the
run but never block publishing (maintainer decision, 2026-11-30).

## Running locally

```bash
# Unit tier, Debug and Release (the .NET 10 JIT bug of AGENTS.md only showed in Release)
dotnet test tests/Sufficit.Graphics.Tests --filter "Category!=Gpu&Category!=Samples&Category!=Blender"
dotnet test tests/Sufficit.Graphics.Tests -c Release --filter "Category!=Gpu&Category!=Samples&Category!=Blender"

# Everything that this machine can run (the rest is reported as skipped with what to install)
dotnet test Sufficit.Graphics.slnx

# GPU tier: fail instead of skipping when there is no adapter
SUFFICIT_GRAPHICS_REQUIRE_GPU=1 dotnet test tests/Sufficit.Graphics.Tests --filter "Category=Gpu"

# Samples tier
tests/samples/fetch-samples.sh                    # about 150 MB into tests/samples/downloads (git-ignored)
tests/visual/fetch-models.sh /tmp/parity          # DamagedHelmet and friends into /tmp/parity/models
SUFFICIT_GRAPHICS_MODELS=/tmp/parity/models dotnet test tests/Sufficit.Graphics.Tests --filter "Category=Samples|Category=Blender"

# Leave out the timing tests on a saturated machine
dotnet test tests/Sufficit.Graphics.Tests --filter "Category!=Benchmark"
```

### The native GPU on Linux

Dawn (`webgpu_dawn.so` from WebGPUSharp) links `libc++.so.1`, `libc++abi.so.1` and `libunwind.so.1`. Either install
`libc++1` and `libunwind-18` (or `-19`), or point `LD_LIBRARY_PATH` at a directory that has them. The Android NDK ships
all three; `libunwind.so` only needs a `.so.1` link:

```bash
ndk=~/Android/Sdk/ndk/29.0.14206865/toolchains/llvm/prebuilt/linux-x86_64/lib
mkdir -p /tmp/sg-libcxx
ln -sf $ndk/libc++.so.1 $ndk/libc++abi.so.1 /tmp/sg-libcxx/ && ln -sf $ndk/libunwind.so /tmp/sg-libcxx/libunwind.so.1
LD_LIBRARY_PATH=/tmp/sg-libcxx SUFFICIT_GRAPHICS_REQUIRE_GPU=1 dotnet test tests/Sufficit.Graphics.Tests --filter "Category=Gpu"
```

`ldd $(find ~/.nuget/packages/webgpusharp -path '*linux-x64/native/webgpu_dawn.so' | head -1) | grep 'not found'`
lists what is still missing. Without a GPU driver, `mesa-vulkan-drivers` gives the CPU adapter lavapipe;
`VK_ICD_FILENAMES=/usr/share/vulkan/icd.d/lvp_icd.json` forces it. Each GPU test prints the adapter it ran on
(`--logger "console;verbosity=detailed"`).

### Environment variables

| Variable | Effect |
|---|---|
| `SUFFICIT_GRAPHICS_REQUIRE_GPU=1` | A missing native adapter fails the `Gpu` tests instead of skipping them. CI sets it. |
| `SUFFICIT_GRAPHICS_SAMPLES=<dir>` | Where `fetch-samples.sh <dir>` wrote the samples (default `tests/samples/downloads`). |
| `SUFFICIT_GRAPHICS_MODELS=<dir>` | Directory with `DamagedHelmet.glb` (`tests/visual/fetch-models.sh <x>` writes `<x>/models`) for the native/browser parity test. |
| `SUFFICIT_BLENDER=<path>` | The Blender executable, when it is not on the `PATH`. |
| `SG_MESHOPT_DIR=<dir>` | Extra gltfpack triples (`<name>-ref.glb`, `<name>-c.glb`, `<name>-cc.glb`) for `MeshoptTests`, next to the committed `fixtures/meshopt`. |
| `SUFFICIT_GRAPHICS_UPDATE_PACKET_GOLDEN=1` | `PacketGoldenTests` rewrites `fixtures/packet-golden.txt` instead of comparing. Only for an intended packet change; a refactor must keep every hash. The hashes are compared only where the maths fingerprint in the file matches (elsewhere the test checks determinism). |
| `LD_LIBRARY_PATH` | Linux only: where Dawn finds libc++ and libunwind (see above). |

## Coverage

`tests/coverage.sh [unit|gpu|samples|all] [Debug|Release] [out]` runs a tier with coverlet (`coverage.runsettings`) and
prints ReportGenerator's per-assembly summary (`<out>/report/Summary.txt`, default `TestResults/coverage`). In CI the
unit (Linux Debug) and GPU (Linux) jobs append it to the job summary and the unit job uploads the report. There is no
threshold yet.

Baseline (2026-11-29, Linux, Debug; line coverage, branch coverage in brackets):

| Assembly | Unit tier | All tiers (lavapipe, samples, no Blender) |
|---|---|---|
| Sufficit.Graphics | 94.8% | 96.4% |
| Sufficit.Graphics.Formats.Blender | 76.9% | 85.7% |
| Sufficit.Graphics.Formats.Gltf | 96.2% | 96.2% |
| Sufficit.Graphics.Formats.Gltf.Draco | 88.1% | 94.1% |
| Sufficit.Graphics.Formats.Obj | 75.0% | 75.0% |
| Sufficit.Graphics.Physics | 99.4% | 99.4% |
| Sufficit.Graphics.WebGpu | 85.6% | 86.9% |
| Sufficit.Graphics.WebGpu.Native | 10.4% | 92.2% |
| Sufficit.Graphics.WebGpu.Native.Ktx2 | 66.2% | 98.7% |
| **Total** | **76.7% (68.3%)** | **92.0% (79.4%)** |

The GPU tier alone covers 45.7% (33.7%). What stays uncovered in `Sufficit.Graphics.WebGpu` is the Blazor side
(`WebGpuRenderer`, `WebGpuView`, `FrameExports`, `PointerPick`), which only the browser tools below exercise.

## Browser and fidelity tools

These are not part of `dotnet test`; see AGENTS.md (Validation) for the flags.

- **Visual regression:** `npm ci --prefix tests/visual`, `tests/visual/fetch-models.sh <wwwroot>`, then
  `node tests/visual/run.mjs <wwwroot>` against `tests/visual/goldens` (scenarios in `scenarios.json`; `--only <name>`
  runs one). `--worker` renders every scenario in the viewer's rendering worker (`worker=1`) against the same goldens
  (results in `output-worker`). The Pages workflow runs both paths in parallel jobs and blocks the deploy on a
  regression. After an intended visual change, regenerate with `--update` (main thread only) and commit the goldens with
  the change.
- **Pixel readback:** `node tests/visual/readback.mjs <wwwroot>` (set `TMPDIR` to keep the browser profile out of `/tmp`)
  opens the viewer with `readback=1`: the main-thread executor's `ReadPixelsAsync` must equal a page screenshot of the
  canvas, a region its crop and the linear scene finite half floats; a renderer created through the worker host's
  JSImport channel on an `OffscreenCanvas` must draw the same image and post it with `PostPixelsAsync`; a raw texture
  edited in place must change colour on both channels. A second page runs the probe in the viewer's rendering worker
  (`worker=1`, a real dedicated `Worker`): output, region and linear scene posted with `PostPixelsAsync` against its
  screenshot and the main thread, a raw texture edited in place, and the bytes steady frames allocate in each runtime
  (status line held; at most 16 per frame on AOT builds, reported only on interpreted ones).
- **Fidelity:** `tools/fidelity/render.mjs` (one Khronos Render Fidelity scenario), `render-all.mjs` (all of them) and
  `score.mjs` (RMS dB against Cycles); results in `docs/FIDELITY-RESULTS.md`.
- **Real GPU:** `tools/bench/gpu-bench.mjs` (fps, draws, C#/JS ms per scenario) and `tools/bench/gpu-capture.mjs`
  (canvas captures compared with the goldens where page screenshots are black).
- **Native offscreen:** `dotnet run --project tools/Sufficit.Graphics.Cli -- render <model|demo:...> out.png --compare <golden.png>`.

## Layout and adding a test

Folders follow the area under test; every file keeps the namespace `Sufficit.Graphics.Tests` (no `using` changes when
a file moves).

| Folder | Contents |
|---|---|
| `Core/` | scene graph, animation, geometry, materials, effects (`Sufficit.Graphics`) |
| `Formats/Gltf`, `Formats/Draco`, `Formats/Meshopt`, `Formats/Obj`, `Formats/Blender` | readers, writers and decoders |
| `WebGpu/FramePacket` | frame packet layout, deltas, part table, allocation and frame budgets, packet goldens (`PacketGoldenTests`) |
| `WebGpu/Lighting`, `WebGpu/Shadows`, `WebGpu/Materials`, `WebGpu/Effects`, `WebGpu/Wgsl` | what `FrameBuilder` and the shaders decide |
| `WebGpu/` | picking and the availability message |
| `Native/` | the desktop executor (`Sufficit.Graphics.WebGpu.Native`, KTX2/WebP decoding) |
| `Physics/` | `Sufficit.Graphics.Physics` |
| `Viewer/` | what the viewer's page and its rendering worker (`worker=1`) share: query options, `ViewerSession`, the worker's controls and overlay (viewer files linked into the project) |
| `Repository/` | repository rules: `SourceLayoutTests` (one class per file, 400 lines) and `TestCategoryTests` |
| `Infrastructure/` | helpers: `PacketReader`, `TestScenes`, `PacketScenarios` (deterministic frame sequences over the viewer's demos, linked into the project), `GeometryMatch`, `NativeGpu`, `SampleAssets`, `RepositoryPaths`, `TestCategory`, `GpuCollection`, `MemoryCollection` (classes measuring process-wide memory run alone); `Fakes/` holds test doubles |
| `fixtures/` | small committed inputs (gltfpack outputs for meshopt) and `packet-golden.txt` (SHA-256 of every frame of `PacketScenarios`) |

To add a test:

1. Put it in the folder of the area it tests, one class per file, at most 400 lines (`SourceLayoutTests`). Name the
   class `<Subject>Tests` and the methods as sentences of the expected behaviour (`OnlyChangedSlotsAreResent`).
2. Use the helpers instead of new copies: `RepositoryPaths` for paths, `TestScenes` for scenes, `PacketReader` for
   packets, `NativeGpu.Create` for a renderer, `SampleAssets.Require`/`RequireModel` for downloaded files.
3. If it needs a GPU, samples or Blender, use `[SkippableFact]`/`[SkippableTheory]` and add
   `[Trait(TestCategory.Name, TestCategory.Gpu)]` (or `Samples`, `Blender`) to the method or class. A class with GPU
   tests also gets `[Collection(GpuCollection.Name)]`: concurrent Dawn devices crashed the test host on WARP.
   `TestCategoryTests` enforces both. Timing assertions get `TestCategory.Benchmark` and loose ceilings.
4. Run it in Debug and Release.
