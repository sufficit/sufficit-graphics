# Renderer comparison and improvement roadmap

Research date: 2026-11-28. Subject: the own WebGPU renderer (`Sufficit.Graphics.WebGpu`, 1.0.8)
compared with the best open-source renderers on GitHub. For library-level competitors (SharpGLTF,
Stride, Evergine, Blazor wrappers), see [RESEARCH-SIMILAR-PROJECTS.md](RESEARCH-SIMILAR-PROJECTS.md).

## Method

1. **Reference images.** The Khronos [glTF Render Fidelity](https://github.khronos.org/glTF-Render-Fidelity)
   project ([repository](https://github.com/KhronosGroup/glTF-Render-Fidelity)) renders the same
   sample models in about 10 engines (Babylon.js, Filament, three.js/model-viewer, the glTF Sample
   Viewer, Rhodonite) and in path tracers (Blender Cycles, Dassault STELLAR, V-Ray,
   three-gpu-pathtracer) that serve as ground truth. We rendered DamagedHelmet and
   MetalRoughSpheres with our renderer and compared them with those goldens.
2. **Feature survey** of the leading renderers:
   - [three.js WebGPURenderer/TSL](https://threejs.org/manual/en/webgpurenderer)
   - [Babylon.js 9](https://blogs.windows.com/windowsdeveloper/2026/03/26/announcing-babylon-js-9-0)
   - [Filament](https://google.github.io/filament/Filament.html)
   - [Bevy](https://bevy.org/news/bevy-0-12/)
   - [PlayCanvas](https://developer.playcanvas.com/user-manual/graphics)
   - [glTF Sample Renderer](https://npmjs.com/package/@khronosgroup/gltf-viewer)

Our renders (headless Chrome, SwiftShader WebGPU, default lighting, 1.0.8):

| DamagedHelmet | MetalRoughSpheres |
|---|---|
| ![](images/webgpu-DamagedHelmet-2026-11-28.webp) | ![](images/webgpu-MetalRoughSpheres-2026-11-28.webp) |

The goldens for the same models are at
[khronos-DamagedHelmet](https://github.khronos.org/glTF-Render-Fidelity) and
`public/thumbnails/goldens/khronos-MetalRoughSpheres/*` in the fidelity repository. They are not
copied here because they are third-party images.

## What the comparison shows

1. **Image-based lighting is the largest gap.** Every reference engine lights the scene with an
   HDR environment. Smooth metals reflect the studio and look silver or gold. In ours they are
   black, because a metal has no diffuse term and a single sun and hemisphere give almost nothing
   to reflect. On MetalRoughSpheres, the whole metal half of the grid is wrong.
2. **Default scene setup differs.** The fidelity setup uses a neutral environment, no ground and a
   front-on camera. The model-viewer team notes that most visible differences between viewers come
   from scene defaults, not from shading ([fidelity notes](https://modelviewer.dev/fidelity)). We
   need a "fidelity" preset to compare like for like.
3. **Shading is close where it applies.** Base colour, normal maps, emissive and texture
   transforms already match Babylon within 1 to 3 levels without tone mapping (see the plan).
4. **Throughput.** MetalRoughSpheres (500k triangles, 100 spheres sharing meshes) ran at 4 fps on
   CPU SwiftShader with the shadow pass. We issue one draw per primitive per pass, with no
   instancing, culling or render bundles.

## Feature matrix

| Capability | Ours 1.0.8 | three.js WebGPU | Babylon.js 9 | Filament | Bevy | glTF Sample Renderer |
|---|---|---|---|---|---|---|
| Metallic-roughness PBR | yes | yes | yes | yes | yes | yes (reference) |
| Image-based lighting (prefiltered specular + diffuse) | **no** | yes | yes | yes | yes | yes |
| Multiple-scattering energy compensation | no | partial | partial | yes | yes | yes |
| Specular anti-aliasing | no | no | yes | yes | no | no |
| HDR render target + post chain | **no** (tone map in the material shader) | yes | yes | yes | yes | yes |
| Tone mappers | PBR Neutral | ACES, AgX, Neutral | ACES, Neutral, more | ACES, AgX, Neutral | many | Neutral, ACES |
| Punctual lights | 8, forward loop | many | many, clustered (9.0) | clustered forward | clustered forward | yes |
| Shadows | 1 directional map, PCF | yes, plus virtual sun shadows (community) | CSM, PCSS | CSM, VSM, PCSS | CSM by default | no |
| KHR material extensions (clearcoat, sheen, transmission, volume, ior, specular, iridescence, anisotropy, dispersion) | **none** | most | most | most | some | all |
| Morph targets | yes (GPU) | yes | yes | yes | yes | yes |
| Instancing / batching | no | BatchedMesh, instances | thin instances | yes | automatic | n/a |
| Render bundles / GPU-driven | no | render bundles (+32% on 8k meshes) | yes | n/a | meshlets (experimental) | n/a |
| Frustum culling | **no** | CPU | CPU | CPU | GPU | n/a |
| Ambient occlusion, bloom, anti-aliasing post | MSAA only | GTAO, bloom, TAA | SSAO2, bloom, TAA, FXAA | SSAO, bloom, TAA, FXAA | SSAO, bloom, TAA, SMAA | none |
| Compressed textures (KTX2/Basis), meshopt, Draco | no | yes | yes | yes | yes | yes |

Sources: [three.js render bundles PR](https://www.github.com/mrdoob/three.js/pull/28347),
[three.js WebGPU manual](https://threejs.org/manual/en/webgpurenderer),
[virtual sun shadows](https://discourse.threejs.org/t/sundial-paged-virtual-sun-shadows-for-three-js-webgpurenderer-mit-on-npm/94912),
[Babylon.js 9 announcement](https://blogs.windows.com/windowsdeveloper/2026/03/26/announcing-babylon-js-9-0),
[Filament documentation](https://google.github.io/filament/Filament.html),
[Bevy 0.12 (clustered forward, CSM)](https://bevy.org/news/bevy-0-12/),
[Bevy meshlets](https://docs.rs/bevy_pbr/latest/src/bevy_pbr/meshlet/mod.rs.html),
[PlayCanvas graphics](https://developer.playcanvas.com/user-manual/graphics),
[glTF Sample Renderer extensions](https://npmjs.com/package/@khronosgroup/gltf-viewer).
"Partial" and "no" cells for other engines are best-effort readings of public documentation.

## Results after R1 + R2 (2026-11-28)

The scenes follow the Render Fidelity configuration: their environment HDRs, a camera at (0, 0, r)
with a 45° vertical field of view, no tone mapping (`?preset=fidelity`). The score is the RMS colour
distance against the Blender Cycles golden in dB; lower is closer.

| Model | Babylon.js | model-viewer (three.js) | glTF Sample Viewer | Ours before | Ours after |
|---|---|---|---|---|---|
| MetalRoughSpheres | -11.85 | -12.50 | -12.56 | metals black | **-12.51** |
| DamagedHelmet | -13.68 | -14.50 | -13.99 | n/a | -10.69 |

The helmet gap is framing (our object is about 4.5% smaller) plus a darker, less warm result that
is still under investigation. Measured on 512-pixel golden thumbnails after the best small
scale/offset alignment for every renderer.

## Improvement roadmap

Ordered by visible impact, then by cost. Each item keeps the architecture: C# decides, JS executes.

### R1. Image-based lighting and a neutral default environment (largest visual gain)

- Load an equirectangular HDR (`.hdr` Radiance RGBE, decoded in C#) or a KTX2 cubemap.
- Prefilter on the GPU with WGSL compute owned by C#: a GGX importance-sampled specular cubemap
  with roughness across mips, diffuse irradiance as 9 spherical-harmonic coefficients computed in
  C#, and a split-sum BRDF LUT generated once. References:
  [Karis split-sum / LearnOpenGL](https://learnopengl.com/PBR/IBL/Specular-IBL) and
  [Bruop IBL](https://bruop.github.io/ibl).
- Multiple-scattering energy compensation
  ([Fdez-Agüera 2019, JCGT](https://www.jcgt.org/published/0008/01/03/paper.pdf)) so rough metals
  are not too dark. VTK 9.6 adopted it for the same reason
  ([VTK note](https://docs.vtk.org/en/latest/release_details/9.6/multiscatter-ibl.html)).
- A procedural neutral "studio room" environment as the default, like model-viewer's neutral
  lighting, so metals look right with zero configuration.

### R2. HDR pipeline and a correct output transform

- Render into `rgba16float`, then run a full-screen output pass: exposure, tone mapping (PBR
  Neutral, AgX, ACES selectable) and the exact sRGB OETF instead of `pow(1/2.2)`.
- This also fixes transparency. Today blending happens after tone mapping and gamma, in display
  space; with an HDR target it happens in linear light, as in every reference engine.
- It enables bloom and the fidelity comparisons (ground-truth renders are linear HDR).

### R3. Material coverage (KHR extensions)

In order of how often they appear in market assets:

1. `KHR_materials_specular` and `ior`, which are cheap.
2. `clearcoat`: car paint and varnished wood.
3. `transmission` and `volume`: glass. These need a copy of the opaque scene as a refraction
   source.
4. `sheen`: fabric.
5. `emissive_strength`, which is already done.
6. `iridescence`, `anisotropy` and `dispersion`.

Also apply `KHR_texture_transform` and `texCoord` to every slot (today only base colour) and use
the `TANGENT` attribute when present instead of always deriving the frame from screen derivatives.

### R4. Image quality (done 2026-11-29, except TAA)

- Geometric specular anti-aliasing (Tokuyoshi and Kaplanyan; Unity HDRP uses it): this removes
  sparkling highlights on curved, shiny surfaces
  ([JCGT 2021](https://www.jcgt.org/published/0010/02/02/paper-lowres.pdf)).
- Alpha-to-coverage for `MASK` materials under MSAA (foliage in Ultima).
- Ambient occlusion (GTAO), bloom, and FXAA/TAA as optional passes.

### R5. Shadows for large worlds (Ultima)

- Cascaded shadow maps for the sun, as Bevy does by default.
- Spot and point shadows; alpha-tested casters (foliage); optional PCSS soft shadows.
- Reverse-Z with a `depth32float` buffer for precision over kilometres.

### R6. Throughput

- **Instancing.** Draws that share mesh, material and pipeline collapse into one instanced draw.
  MetalRoughSpheres would go from 100 draws to about 2. Batching and render bundles together give
  the largest wins
  ([three.js PR](https://www.github.com/mrdoob/three.js/pull/28347)).
- **Frustum culling in C#** (bounds per node), then GPU culling with all indirect arguments in a
  single buffer
  ([Toji, indirect draws](https://toji.dev/webgpu-best-practices/indirect-draws)).
- **Render bundles** for static parts of the scene
  ([Toji, render bundles](https://toji.dev/webgpu-best-practices/render-bundles)).
- **Delta packets.** Send only transforms that changed. Today every object is re-sent every frame.
- **Clustered forward lighting** beyond 8 lights (Filament, Bevy, PlayCanvas, Babylon 9).
- **Asset compression.** KTX2/Basis transcoding (WASM), and `EXT_meshopt_compression` decoding in
  C#.

### R7. Fidelity as a test (CI goldens and the full local suite done 2026-11-29)

Full-suite results: [FIDELITY-RESULTS.md](FIDELITY-RESULTS.md) (-16.85 dB mean against Cycles; Babylon.js -17.50).


- Add a "fidelity" preset matching the Render Fidelity scenes (neutral environment, no ground,
  front camera, linear output).
- Render the fidelity models in CI (headless SwiftShader) and fail on regressions against our own
  goldens.
- Once R1 and R2 land, register as a renderer in the Render Fidelity generator; it supports
  external renderers through configuration
  ([model-viewer issue](https://github.com/google/model-viewer/issues/4483)). Being listed next to
  three.js, Babylon and Filament is also the strongest way to publicise the library.

## Suggested order

R1 + R2 together, since IBL needs the HDR target, then R6 instancing and culling, then R3 (specular,
ior, clearcoat, transmission), then R5 for Ultima, then R4. Run R7 continuously from R2 on.
