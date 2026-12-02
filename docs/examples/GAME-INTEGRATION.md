# Notes for game integrators

What a game built on Sufficit.Graphics (Ultima is the first) can use instead of its own workarounds. The library stays a
visualisation component (see [AGENTS.md](../../AGENTS.md)); these are the parts a game needs that a visualiser needs too.

## Textures computed on the CPU (C34)

`Image.FromPixels(width, height, texels, format)` uploads raw texels as they are: no PNG encode in C#, no decode in the
executor. Rows run from the top of the image, like a PNG's, so code that mirrored V for an encoded image keeps doing so.
Formats: `ImagePixelFormat.Rgba8` (sRGB or linear, as the slot reads it), `Rgba16Float` (linear half floats) and `R8`
(linear, read as `(r, 0, 0, 1)`). Mips are built on the GPU as for decoded images, the memory estimate counts the
texture at its texel size, and a texture larger than the device allows is halved in C#.

```csharp
var ground = Image.FromPixels(512, 512, rgba);              // per chunk, instead of encoding a PNG
material.BaseColorTexture = new TextureReference { Texture = new Texture { Image = ground } };
// Later, the same chunk repainted: the texels go into the texture the material already binds.
ground.SetPixels(repainted);                                // same size and format; allocates nothing
// Or edit ground.Pixels in place and call ground.MarkPixelsChanged().
```

Renderers compare `Image.Version` once per frame and raw texture (`GpuResources.RefreshTexels`), then write the texels
with `writeTexture` and rebuild the mips. A different size needs a new `Image`. `Image.EncodePng()` gives a file when one
is needed (glTF export does it). `Image.FromRgba` still encodes a PNG, for code that wants the file.

## Reading the rendered image (C34)

Headless browsers with software WebGPU, and canvases in a worker, do not reach page screenshots. Read the frame instead:

```csharp
var frame = await renderer.ReadPixelsAsync();                                  // the next drawn frame, RGBA8, as on screen
var mean = frame.Average();                                                    // RGBA in 0..1 (display-encoded)
var patch = await renderer.ReadPixelsAsync(new PixelRegion(100, 80, 64, 64)); // a region, cut at the edges
var linear = await renderer.ReadPixelsAsync(source: PixelSource.LinearScene); // RGBA16F before bloom and tone mapping
File.WriteAllBytes("frame.png", frame.EncodePng());
```

- In a worker, `await renderer.PostPixelsAsync(port, "lantern")` posts
  `{ sufficitGraphics: "pixels", renderer, tag, width, height, format, data }` to the page (a transferred `Uint8Array`), so
  a browser test can read it from the page.
- Natively, `NativeRenderer.ReadPixels(region, source)` reads the last frame; `Render(w, h)` returns the same bytes.
- `PixelSource.Output` is at the canvas size; `LinearScene` at the render size (smaller under dynamic resolution).
- Nothing is copied while no readback is pending. The first `Output` request reconfigures the canvas with `COPY_SRC`.
- The CLI saves a region or the linear scene: `render ... out.png --region x,y,w,h --linear linear.png`.

## Shapes (C34)

`MeshBuilder.Cylinder`, `Cone`, `TaperedCylinder` (two radii), `Icosphere`, `Torus`, and `Capsule(radius, height,
MeshPivot.Center)` build closed, outward-facing meshes with unit normals, tangents and UVs. Cylinders and cones are
centred by default, as in Babylon.js (`MeshPivot.Base` stands them on y = 0). Babylon.js takes diameters where these
take radii. Babylon.js's `CreateIcoSphere` subdivides each edge into n segments (20n² triangles), while `Icosphere`
splits triangles recursively (20·4ⁿ): Babylon.js 4 is `Icosphere(r, 2)` and Babylon.js 8 is `Icosphere(r, 3)`.

## Bump maps (C34)

A Babylon.js `bumpTexture` is a tangent-space normal map: assign it to `Material.NormalTexture` (if the relief looks
inverted, its green channel follows the other convention: flip it). Height maps become normal maps in C# with
`NormalMaps.FromHeights(width, height, heights, strength)` or `NormalMaps.FromHeightImage(rawImage, strength)`.

## Point lights do not fade like Babylon.js standard materials

The renderer follows glTF `KHR_lights_punctual`: intensity in candela, falloff `1 / d²` times the range window
`clamp(1 - (d / range)⁴, 0, 1)²`, and a diffuse BRDF of `albedo / π`. Babylon.js standard materials fade linearly,
`1 - d / range`, without the π. To match a Babylon.js light of intensity `Ib` at a reference distance `d0`, use

`I = Ib · π · d0² · (1 - d0 / range) / clamp(1 - (d0 / range)⁴, 0, 1)²`

The pools differ in shape (bright near the source, a long tail), so pick `d0` where the comparison matters. The PBR
falloff is not changed to imitate the linear one.

## Rendering in a worker

The viewer's `worker=1` mode (`samples/Sufficit.Graphics.Viewer`, checkpoint 4 of
[worker hosting](../activities/202612021321-worker-hosting.md)) is a complete host to copy from:

- Boot. A Blazor app's published `_framework/dotnet.js` carries its boot configuration (.NET 10), so a module worker can
  `import("./_framework/dotnet.js")`, call `dotnet.create()` and `getAssemblyExports(...)` without Blazor and without a
  second project: the worker loads the files the page already cached, and the AOT build serves both
  (`wwwroot/viewer-worker.js`). Listen with `addEventListener("message")`, not `onmessage`, and queue messages until the
  runtime is ready.
- Input. The page keeps the DOM canvas element for layout and events: a `ResizeObserver` sends the CSS size and
  `devicePixelRatio` (`ResizeAsync`), pointer events in CSS pixels relative to the canvas go to `PointerAsync` (down, move,
  up, cancel, with the canvas size on release so a click picks), the wheel to `WheelAsync` (`wwwroot/viewer-worker-page.js`).
- Labels and pixels. `renderer.SendAnnotations()` in the worker and `receiveAnnotations(worker, canvas, layer, { create })`
  on the page; `PostPixelsAsync(null, tag)` posts `{ sufficitGraphics: "pixels", tag, ... }` to the page's `Worker`.
- Frame callbacks. On Mono WebAssembly a completed `async ValueTask` method still allocated (80 bytes per frame AOT, 208
  interpreted; CoreCLR allocates nothing), so the viewer's per-frame callback returns a completed `ValueTask` without an
  async method and goes async only when it must await (`ViewerSession.AdvanceAsync` and `WhenStatus`). With that, steady
  frames allocate nothing in the worker or on the page (`tests/visual/readback.mjs`).

