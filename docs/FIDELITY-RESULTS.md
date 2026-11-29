# glTF Render Fidelity results

Run date: 2026-11-29. Renderer: Sufficit.Graphics viewer with the fidelity fixes committed on 2026-11-29, Release WASM,
headless Chrome with SwiftShader WebGPU. Generator: [glTF-Render-Fidelity-Generator](https://github.com/KhronosGroup/glTF-Render-Fidelity-Generator)
`deaaba0`, with `sufficit-graphics` added as a command renderer (`tools/fidelity/render.mjs`).

Metric: the generator's RMS of the pixelmatch YIQ colour delta over the candidate's visible pixels, blended over
white, in dB against the Blender Cycles golden (`tools/fidelity/score.mjs`). Lower is closer. The other columns
score the other renderers' published goldens with the same code.

Excluded for us: `khronos-MetalRoughSpheres-LDR` (a JPEG environment; we decode Radiance `.hdr` only) and
`khronos-SpecGlossVsMetalRough` (requires `KHR_materials_pbrSpecularGlossiness`).

## Summary

The means cover slightly different scenario sets: each renderer has its own exclusions.

| Renderer | Mean dB vs Cycles (scenarios) |
|---|---|
| sufficit-graphics | -16.85 (85) |
| babylon | -17.50 (84) |
| model-viewer | -17.55 (84) |
| gltf-sample-viewer | -17.60 (85) |
| filament | -18.24 (85) |
| three-gpu-pathtracer | -17.99 (64) |
| stellar | -24.01 (31) |
| vray | n/a: one V-Ray golden is identical to Cycles (61) |

The largest remaining gaps against the median of the other renderers are missing features, tracked in C15e:
`MultiUVTest` (a second texture coordinate set), `SheenCloth` and `SheenChair` (sheen textures), `UnlitTest`
(colour), `SciFiHelmet` and `Corset`.

## Per scenario

| Scenario | sufficit-graphics | babylon | model-viewer | gltf-sample-viewer | filament | three-gpu-pathtracer | stellar | vray |
|---|---|---|---|---|---|---|---|---|
| DirectionalLightTest | -20.96 | -21.03 | -21.02 | -21.38 | -21.44 | -23.47 |  | -21.21 |
| khronos-ABeautifulGame | -15.47 | -16.75 | -16.64 | -15.63 | -16.62 | -21.67 | -27.24 |  |
| khronos-AlphaBlendModeTest | -13.20 | -13.00 | -13.41 | -13.43 | -13.36 | -13.51 |  | -13.52 |
| khronos-AnimatedCube | -15.29 | -15.39 | -15.16 | -15.40 | -15.86 | -15.25 |  | -15.39 |
| khronos-AnimatedMorphCube | -23.69 | -25.34 | -24.29 | -24.74 | -26.32 | -24.51 |  | -26.04 |
| khronos-AnimatedTriangle | -13.85 | -16.31 | -15.79 | -16.24 | -16.39 |  |  | -10.76 |
| khronos-AnisotropyBarnLamp | -10.37 | -8.99 |  | -9.45 | -10.14 |  |  |  |
| khronos-AnisotropyRotationTest | -14.59 | -13.48 | -13.00 | -14.95 | -15.79 |  |  |  |
| khronos-AnisotropyStrengthTest | -16.21 | -15.49 | -15.32 | -17.42 | -17.06 |  |  |  |
| khronos-AntiqueCamera | -12.55 | -12.06 | -13.20 | -12.08 | -14.02 | -16.54 | -25.19 | -18.67 |
| khronos-AttenuationTest | -21.69 | -19.27 | -20.84 | -20.43 | -19.66 | -20.34 | -21.96 |  |
| khronos-Avocado | -25.68 | -24.34 | -26.74 | -26.06 | -25.16 | -23.47 | -32.66 | -23.17 |
| khronos-BarramundiFish | -13.82 | -14.84 | -14.73 | -13.65 | -14.84 | -21.90 | -27.65 | -18.98 |
| khronos-BoomBox | -12.81 | -14.92 | -16.51 | -15.94 | -17.28 | -14.15 | -15.78 | -19.06 |
| khronos-BoomBoxWithAxes | -12.10 | -14.85 | -15.67 | -14.26 | -16.56 | -14.84 |  | -19.24 |
| khronos-Box | -21.15 | -26.09 | -19.03 | -24.49 | -26.96 | -21.78 |  | -23.30 |
| khronos-BoxAnimated | -4.59 | -4.56 | -4.56 | -4.77 | -4.80 | -4.85 |  | -4.67 |
| khronos-BoxInterleaved | -22.73 | -20.88 | -19.69 | -22.29 | -20.92 |  |  | -18.12 |
| khronos-BoxTextured | -22.68 | -23.95 | -24.29 | -22.50 | -30.55 | -23.35 |  | -30.79 |
| khronos-BoxTexturedNonPowerOfTwo | -22.69 | -29.91 | -24.29 | -30.25 | -30.55 | -22.52 |  | -30.78 |
| khronos-BoxVertexColors | -12.49 | -9.18 | -10.37 | -9.47 | -11.10 | -8.03 |  | -18.92 |
| khronos-BrainStem | -5.55 | -5.68 | -5.11 | -5.48 | -6.67 | -3.78 |  | -4.13 |
| khronos-CesiumMan | -18.66 | -20.00 | -19.47 | -20.55 | -20.87 | -20.69 | -32.34 | -24.13 |
| khronos-CesiumMilkTruck | -20.21 | -20.74 | -20.59 | -20.83 | -19.76 | -20.83 | -24.36 | -20.45 |
| khronos-ClearCoatCarPaint | -21.75 | -25.18 | -22.75 | -18.25 | -25.74 | -20.94 |  |  |
| khronos-ClearCoatTest | -10.51 | -11.91 | -10.72 | -10.39 | -11.34 | -13.41 | -16.54 | -16.15 |
| khronos-Corset | -16.40 | -19.62 | -19.81 | -18.51 | -21.68 | -21.85 | -21.08 | -21.68 |
| khronos-Cube | -25.59 | -27.09 | -26.25 | -30.71 | -28.24 | -24.52 | -36.28 | -28.85 |
| khronos-DamagedHelmet | -13.51 | -15.57 | -16.26 | -15.14 | -15.36 | -15.54 | -16.96 | -20.89 |
| khronos-DragonAttenuation | -12.82 | -12.57 | -12.58 | -12.47 | -12.43 | -17.16 | -23.24 |  |
| khronos-Duck | -20.43 | -23.80 | -22.79 | -24.43 | -24.20 | -23.26 | -35.50 | -27.31 |
| khronos-EmissiveStrengthTest | -14.18 | -15.08 | -14.67 | -15.43 | -15.20 | -20.02 | -18.65 | -27.70 |
| khronos-EnvironmentTest | -16.15 | -16.85 | -16.58 | -17.12 | -18.81 | -16.12 |  | -12.97 |
| khronos-FlightHelmet | -13.42 | -14.09 | -12.29 | -13.10 | -15.25 | -19.04 | -28.10 | -21.61 |
| khronos-Fox | -22.03 | -18.28 | -23.53 | -20.90 | -23.57 | -21.69 |  | -Infinity |
| khronos-GlamVelvetSofa | -15.63 | -16.75 | -18.89 | -15.52 | -16.60 | -19.20 | -29.79 |  |
| khronos-GlassHurricaneCandleHolder | -7.29 | -7.78 | -8.92 | -8.94 | -9.54 | -14.03 |  |  |
| khronos-GlassVaseFlowers | -10.75 | -10.16 | -7.02 | -9.68 | -10.98 | -8.80 |  |  |
| khronos-InterpolationTest | -15.81 | -17.49 | -16.91 | -17.80 | -17.98 | -17.46 |  | -17.57 |
| khronos-IridescenceDielectricSpheres | -15.71 | -18.61 | -18.52 | -18.89 | -18.33 | -19.19 |  |  |
| khronos-IridescenceLamp | -12.67 | -13.03 | -13.27 | -13.33 | -13.06 |  |  |  |
| khronos-IridescenceMetallicSpheres | -12.93 | -11.77 | -11.90 | -12.74 | -13.42 | -13.72 |  |  |
| khronos-IridescenceSuzanne | -13.41 | -14.36 | -14.86 | -15.18 | -14.63 |  |  |  |
| khronos-IridescentDishWithOlives | -9.35 |  | -12.27 | -11.74 | -12.01 | -14.16 | -20.23 |  |
| khronos-Lantern | -17.23 | -19.23 | -19.21 | -17.43 | -20.11 | -20.86 | -19.75 | -20.59 |
| khronos-LightsPunctualLamp | -11.32 | -12.63 | -11.47 | -11.44 | -12.00 | -12.05 | -11.70 | -9.11 |
| khronos-MaterialsVariantsShoe | -19.34 | -20.06 | -19.45 | -20.56 | -22.13 | -19.59 | -30.42 |  |
| khronos-MetalRoughSpheres | -19.16 | -17.93 | -18.43 | -19.23 | -19.03 | -20.26 | -28.74 | -26.63 |
| khronos-MetalRoughSpheres-HDR | -13.09 | -13.39 | -12.25 | -12.92 | -12.85 | -13.86 | -23.11 | -24.89 |
| khronos-MetalRoughSpheresNoTextures | -12.22 | -14.03 | -14.96 | -15.29 | -14.99 | -15.38 |  | -16.18 |
| khronos-MorphPrimitivesTest | -18.26 | -23.89 | -19.04 | -23.31 | -24.60 | -22.04 |  | -21.31 |
| khronos-MorphStressTest | -8.23 | -13.24 | -12.45 | -13.33 | -14.56 | -20.15 |  | -22.09 |
| khronos-MosquitoInAmber | -16.83 | -17.04 | -17.37 | -17.48 | -17.89 | -16.19 | -17.96 |  |
| khronos-MultiUVTest | -16.95 | -23.43 | -32.48 | -30.92 | -26.72 |  |  | -11.57 |
| khronos-NegativeScaleTest | -14.29 | -15.09 | -15.29 | -15.18 | -15.17 | -17.14 |  |  |
| khronos-NormalTangentMirrorTest | -12.94 | -12.32 | -16.22 | -15.53 | -16.55 |  |  | -17.36 |
| khronos-NormalTangentTest | -14.00 | -13.94 | -17.47 | -16.84 | -18.00 |  |  | -17.04 |
| khronos-OrientationTest | -17.35 | -18.24 | -17.40 | -17.69 | -17.81 | -22.39 |  | -26.72 |
| khronos-RecursiveSkeletons | -11.99 | -10.80 | -13.65 | -12.04 | -6.56 | -7.36 |  | -5.15 |
| khronos-RiggedFigure | -20.01 | -21.79 | -22.41 | -22.89 | -23.23 | -20.90 |  | -25.59 |
| khronos-RiggedSimple | -22.97 | -30.44 | -25.35 | -31.05 | -28.49 | -21.06 |  | -26.19 |
| khronos-SciFiHelmet | -13.87 | -18.85 | -17.91 | -14.78 | -19.30 | -22.36 | -25.36 | -19.91 |
| khronos-SheenChair | -10.89 | -17.82 | -16.94 | -17.75 | -18.42 | -19.50 | -25.66 |  |
| khronos-SheenCloth | -10.33 | -19.55 | -18.14 | -17.32 | -19.91 | -20.89 | -22.79 | -19.86 |
| khronos-SimpleMeshes | -31.57 | -19.95 | -25.31 | -22.58 | -23.96 |  |  | -18.15 |
| khronos-SimpleMorph | -12.05 | -14.84 | -14.01 | -14.49 | -16.56 |  |  | -17.98 |
| khronos-SimpleSkin | -34.28 | -20.10 | -25.00 | -22.76 | -22.80 |  |  | -18.14 |
| khronos-SimpleSparseAccessor | -32.15 | -20.32 | -25.24 | -22.67 | -23.28 |  |  | -18.15 |
| khronos-SpecularTest | -13.19 | -14.63 | -14.35 | -14.46 | -13.10 | -19.88 |  |  |
| khronos-Sponza | -6.94 | -6.25 | -6.08 | -6.39 | -6.12 |  |  | -37.45 |
| khronos-Suzanne | -13.63 | -14.03 | -14.73 | -13.49 | -14.60 | -21.96 | -33.67 | -22.41 |
| khronos-TextureCoordinateTest | -22.15 | -20.31 | -24.98 | -24.37 | -23.12 | -22.93 |  | -24.47 |
| khronos-TextureEncodingTest | -21.23 | -22.28 | -22.00 | -23.04 | -21.94 | -21.38 |  | -14.99 |
| khronos-TextureLinearInterpolationTest | -18.57 | -15.83 | -16.15 | -15.84 | -16.25 | -15.81 |  | -15.04 |
| khronos-TextureSettingsTest | -18.14 | -18.22 | -18.45 | -18.39 | -18.16 | -14.41 |  | -15.67 |
| khronos-TextureTransformMultiTest | -11.83 | -14.20 | -14.16 | -14.03 | -13.97 |  |  |  |
| khronos-TextureTransformTest | -24.22 | -26.47 | -26.46 | -26.03 | -25.31 | -8.14 |  | -7.26 |
| khronos-ToyCar | -14.27 | -13.41 | -11.87 | -14.47 | -14.03 | -12.94 | -17.82 | -16.69 |
| khronos-TransmissionRoughnessTest | -18.10 | -17.47 | -18.02 | -18.10 | -17.53 |  | -17.50 |  |
| khronos-TransmissionTest | -14.85 | -15.03 | -14.60 | -15.06 | -15.24 |  | -16.29 |  |
| khronos-Triangle | -34.17 | -23.17 | -25.48 | -24.00 | -23.04 |  |  | -18.14 |
| khronos-TriangleWithoutIndices | -34.17 | -23.17 | -25.48 | -24.00 | -23.04 |  |  | -Infinity |
| khronos-TwoSidedPlane | -20.02 | -22.26 | -18.61 | -21.83 | -23.15 | -21.46 |  | -27.02 |
| khronos-UnlitTest | -19.85 | -31.92 | -19.85 | -19.85 | -31.22 |  |  |  |
| khronos-VertexColorTest | -22.10 | -25.73 | -25.27 | -24.86 | -24.67 | -24.77 |  | -22.30 |
