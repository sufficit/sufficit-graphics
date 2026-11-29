# Sufficit.Graphics

A C# 3D graphics library inspired by [Babylon.js](https://www.babylonjs.com/). You build, load
and animate scenes in .NET. The scene model does not depend on the GPU backend, so the backend
can be swapped.

- **Scene model in pure C#.** Nodes, meshes, PBR materials (metallic-roughness), textures,
  cameras, punctual lights, skins, morph targets, keyframe animation with cross-fade, and
  procedural meshes. No GPU dependency; trimmable and AOT-compatible.
- **Formats.** glTF 2.0 and GLB, both read and write. OBJ and MTL, read only.
- **Character physics.** de Leva segment masses, centre of mass, damped pendulums for limbs,
  and an inverted-pendulum balance controller. Balance profiles (`normal`, `drunk`,
  `focused`, `fatigued`, or blends) can be switched by game events.
- **Native WebGPU renderer for Blazor.** C# owns the WGSL shaders (metallic-roughness PBR),
  the camera, skinning matrices, transparency sorting and the per-frame draw list. A thin
  JavaScript layer only forwards resources and one binary packet per frame to `navigator.gpu`.
- **Babylon.js backend for Blazor.** A compatibility backend: the C# scene stays
  authoritative, Babylon.js draws it and skins on the GPU, with bones linked to the nodes you
  animate in C#.

[Live viewer](https://sufficit.github.io/sufficit-graphics/) ·
[Plan](docs/PLAN-GRAPHICS.md) ·
[Similar projects and opportunities](docs/RESEARCH-SIMILAR-PROJECTS.md) ·
[Renderer comparison](docs/RESEARCH-RENDERER-COMPARISON.md)

## Packages

| Package | Contents |
|---|---|
| `Sufficit.Graphics` | Scene graph, assets, animation, `MeshBuilder` |
| `Sufficit.Graphics.Formats.Gltf` | `GltfReader` (glTF and GLB) and `GltfWriter` (GLB) |
| `Sufficit.Graphics.Formats.Obj` | `ObjReader` (OBJ and MTL) |
| `Sufficit.Graphics.Physics` | `BalanceController`, `DampedPendulum`, `SegmentMassTable`, `SupportPolygon` |
| `Sufficit.Graphics.WebGpu` | `<WebGpuView>` component and `WebGpuRenderer` (own renderer, WebGPU) |
| `Sufficit.Graphics.Babylon` | `<BabylonView>` component and `BabylonRenderer` (Babylon.js backend) |
| `Sufficit.Graphics.Cli` | `sufficit-graphics inspect` and `convert` (.NET tool) |

## glTF coverage

The reader supports:

- Embedded, external and GLB buffers.
- Sparse accessors and normalised or quantised attributes (`KHR_mesh_quantization`).
- All primitive modes.
- Skins, morph targets, and animations with `LINEAR`, `STEP` and `CUBICSPLINE`
  interpolation, including weights.
- Cameras.
- Extensions: `KHR_lights_punctual`, `KHR_texture_transform`, `KHR_materials_unlit`,
  `KHR_materials_emissive_strength`, `EXT_texture_webp`, and `KHR_texture_basisu`
  (passed through to the backend).

Files that require an extension the reader does not support, such as Draco or meshopt, fail
with a clear message.

Validated against 24 Khronos glTF sample assets and 150 production assets. The production
assets are Quaternius characters with 65 joints and 43 clips, Stylized Nature MegaKit
glTF and OBJ files, and Ultima's GLBs. Every asset also passes a GLB round trip.

## Usage

```csharp
using Sufficit.Graphics;
using Sufficit.Graphics.Animation;
using Sufficit.Graphics.Formats.Gltf;

var scene = GltfReader.Load("character.glb");
var player = new AnimationPlayer();
player.Play(scene.FindAnimation("Walk_Loop")!);
player.Update(1 / 60f);          // writes the pose into the nodes
GltfWriter.Save(scene, "copy.glb");
```

Blazor with the native WebGPU renderer (no third-party engine):

```razor
<WebGpuView Scene="scene" OnFrame="dt => { player.Update((float)dt); return ValueTask.CompletedTask; }" />
```

Blazor with the Babylon.js backend (Babylon.js must be on the page, for example
`<script src="https://cdn.babylonjs.com/v9.38.0/babylon.js"></script>`):

```razor
<BabylonView Scene="scene" OnFrame="dt => { player.Update((float)dt); return ValueTask.CompletedTask; }" />
```

Balance with event-driven profiles:

```csharp
using Sufficit.Graphics.Physics;

var balance = new BalanceController(gravity: Gravity.Default) { Profile = BalanceProfile.Normal };
balance.Profile = BalanceProfile.Lerp(BalanceProfile.Normal, BalanceProfile.Drunk, intoxication);
balance.Impulse(new(110, 0), bodyMass: 75, centerHeight: .98);   // N·s
var state = balance.Advance(new BalanceInput(com, leftFoot, rightFoot, soleHalfExtents, speed, dt));
```

Command line:

```bash
dotnet run --project tools/Sufficit.Graphics.Cli -- inspect path/to/assets
dotnet run --project tools/Sufficit.Graphics.Cli -- convert model.obj model.glb
```

## Renderers

The [viewer](https://sufficit.github.io/sufficit-graphics/) uses the native WebGPU renderer
and falls back to Babylon.js when the browser has no WebGPU adapter; `?renderer=babylon`
forces the compatibility backend. On the Khronos samples the two renderers differ
by 1 to 3 levels out of 255 on average per channel without tone mapping. Against the Khronos
glTF Render Fidelity path-traced goldens, `?preset=fidelity` scores -12.5 dB on MetalRoughSpheres,
on par with three.js/model-viewer (-12.5) and ahead of Babylon.js (-11.9); see the
[renderer comparison](docs/RESEARCH-RENDERER-COMPARISON.md).

Viewer query options: `demo=forest&count=N` (instancing and culling stress test), `demo=lake` (water, `calm=1` for
a mirror), `demo=night` (fog, spot and point lights), `wind=`, `winddir=`, `rain=`, `fog=`, `envint=`, `elev=`, `azim=`, `renderer=babylon`, `preset=fidelity`, `env=<url.hdr>` or `env=none`,
`skybox=1`, `tonemap=none|agx|aces`, `exposure=`, `envrot=` (degrees), `bg=r,g,b` (background, 0..1),
`embed=1` (canvas only), `still=1` (rest pose), and `radius=` with `fov=` for a fixed (0, 0, radius) camera.

| | `WebGpu` (own) | `Babylon` |
|---|---|---|
| Shaders and lighting | WGSL in C#, glTF reference BRDF | Babylon.js `PBRMaterial` |
| Skinning | Joint matrices computed in C#, applied on the GPU | Babylon bones linked to C# nodes |
| Browsers | WebGPU (Chrome, Edge, Safari 26, Firefox 141+) | WebGL2 and WebGPU |
| Image-based lighting | Split-sum IBL with GGX prefilter on the GPU, SH9 diffuse, multiple-scattering compensation; `.hdr` environments or the built-in neutral studio; optional skybox | Babylon environment (not wired by default) |
| Output | Linear HDR target (MSAA), specular anti-aliasing, alpha-to-coverage, SSAO, bloom, output pass with PBR Neutral, AgX or ACES and the exact sRGB curve | Babylon image processing |
| Lights | Up to 8 glTF punctual lights (candela/lux per spec), shadow map from the first directional light | Babylon lights (point/spot intensity treated as luminous power) |
| Morph targets | Yes (GPU, weights per frame from C#) | Not yet |
| Nature | Wind (GPU vegetation sway shared with physics drag), rain streaks, wet surfaces, water with Gerstner waves, planar mirror, refraction and foam | No |
| Light effects | Cascaded sun shadows (up to 4, texel-snapped), spot-light shadows, alpha-tested shadow casters, volumetric fog with light cones and point-light halos | Babylon volumetric light (separate) |
| Throughput | Frustum culling in C# (camera, light and mirror), automatic instancing, delta packets (only changed objects are sent), WASM AOT viewer, per-frame C#/JS timings | Babylon scene graph |
| Materials | Metallic-roughness plus `KHR_materials_ior`, `specular`, `clearcoat`, `sheen`, `transmission`, `volume` (factors), `unlit`, `emissive_strength` | Babylon PBR |
| Missing | Textures of the KHR material extensions, KTX2, point-light shadows, second UV set, render bundles, GPU culling | Morph targets |

## Conventions

- Right-handed, +Y up, metres, glTF units (lux and candela for lights).
- `System.Numerics` row-vector matrices. glTF column-major arrays map element by element.
- Default gravity is 9.8 m/s².
- Each class or record lives in its own file, and no file exceeds 400 lines. The test suite
  enforces both rules.

## Development

```bash
dotnet test Sufficit.Graphics.slnx
dotnet run --project samples/Sufficit.Graphics.Viewer
```

FBX and USD are converted to glTF offline. See the [plan](docs/PLAN-GRAPHICS.md).

## License

[MIT](LICENSE)
