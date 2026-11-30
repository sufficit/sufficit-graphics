# glTF Render Fidelity results

Run date: 2026-11-30. Renderer: Sufficit.Graphics viewer after M9 (Render Fidelity encode, computed tangents, exact
diffuse irradiance), Release WASM,
headless Chrome with SwiftShader WebGPU. Generator: [glTF-Render-Fidelity-Generator](https://github.com/KhronosGroup/glTF-Render-Fidelity-Generator)
`deaaba0`, with `sufficit-graphics` added as a command renderer (`tools/fidelity/render.mjs`).

Metric: the generator's RMS of the pixelmatch YIQ colour delta over the candidate's visible pixels, blended over
white, in dB against the Blender Cycles golden (`tools/fidelity/score.mjs`). Lower is closer. The other columns
score the other renderers' published goldens with the same code.

Excluded for us: `khronos-MetalRoughSpheres-LDR` (a JPEG environment; we decode Radiance `.hdr` only).
`khronos-SpecGlossVsMetalRough` renders since C15e (`KHR_materials_pbrSpecularGlossiness` is converted on read); the
generator's `config.json` still excludes us there, so this run used a copy without that exclusion.

## Summary

The means cover slightly different scenario sets: each renderer has its own exclusions.

| Renderer | Mean dB vs Cycles (scenarios) |
|---|---|
| sufficit-graphics | -18.45 (86); -17.56 with the previous goldens (2026-11-29) |
| babylon | -17.47 (85) |
| model-viewer | -17.43 (85) |
| gltf-sample-viewer | -17.57 (86) |
| filament | -18.22 (86) |
| three-gpu-pathtracer | -17.99 (64) |
| stellar | -24.01 (31) |
| vray | n/a: one V-Ray golden is identical to Cycles (62) |

## M9 (2026-11-30): what moved the mean from -17.56 to -18.45

Measured with the browser runs above and a native loop (`sufficit-graphics render` on the real GPU, black and white
captures matted like `render.mjs`, about 2 minutes for the suite); native and browser scores agree within 0.05 dB.

1. **Tone: the Cycles goldens use no Blender view transform.** `test/renderers/blender-cycles/render.py` renders a
   linear EXR (view transform "Standard" does not apply to EXR), multiplies by 1/0.6, applies the three.js ACES fit,
   then `pow(clip(c, 0, 0.9999), 1/2.2)` and truncates to 8 bits. So the Filmic and AgX hypotheses do not apply, and the
   "white materials got worse" trade-off was not a tone problem: Triangle, SimpleMeshes and similar scenes have no
   material, and Blender's importer gives them its default grey diffuse (Cycles 182) while every glTF renderer uses the
   specification's white metal (196 to 203). `ToneMapping.AcesGamma22` reproduces the harness encode; an unlit
   (1, 0.22, 0) now gives exactly (239, 150, 38), against (240, 152, 34) with the sRGB curve. Gain: +0.25 dB offline,
   UnlitTest -31.65 to -31.68.
2. **Tangents.** 13 scenarios have normal maps without TANGENT. The screen-derivative frame differs from the
   MikkTSpace frame Blender computes; the glTF reader now computes tangents (`MeshPrimitive.ComputeTangents`, angle
   weighted, `GltfReadOptions.GenerateMissingTangents`). DamagedHelmet -13.39 to -15.31, ClearCoatCarPaint -21.81 to
   -24.65, NormalTangentTest -14.06 to -16.72, MaterialsVariantsShoe -19.89 to -21.15 (native); flipping the sign
   costs 1 dB, which confirms the convention. ToyCar moved 0.1 dB the other way.
3. **Diffuse irradiance.** Channel means showed rough dielectrics about 15% brighter than Cycles in linear light
   (TextureTransformTest grey pixels: ratio 1.155). Isolated with physics: a white rough quad facing the camera in
   `lightroom_14b.hdr` read 0.577 while the irradiance integrated from the HDR gives 0.505; SH9 gives 0.579 (bands up to
   8 still miss by 1%). The roughness-1 GGX prefilter with N = V = R is exactly the cosine-weighted mean, but it was 4x4
   texels per face (bilinear: 0.589) and its 96 samples read the 2x2 mip of the source (a 45-degree cap came out 16%
   dim). Diffuse now reads that mip, the specular cube keeps 5 levels (16x16 at roughness 1) and the prefilter scales
   its samples with roughness^4 (64x at roughness 1). Native suite: -17.79 (SH9) to -18.26; 16x samples gave -18.18,
   256x -18.27, a 512 cube with 6 levels -18.26. Flat scenes gain most (SimpleSkin +6.3 dB, Triangle +5.8, Cube +3.9).
4. **Camera.** MetalRoughSpheresNoTextures has radius 0: the viewer kept the eye 1 mm from the target, 10% of that
   scene's distance, so the spheres were framed small. Now 1e-6: -12.22 to -15.19.

**DamagedHelmet: -13.37 to -15.54 dB**, inside the other renderers' band (Babylon.js -15.57, model-viewer -16.26,
the Sample Viewer -15.14, Filament -15.36); almost all of it came from the tangents. MetalRoughSpheres -18.87 to
-18.95, BoomBox -16.29 to -16.33, SciFiHelmet -16.01 to -16.10, Corset -18.94 to -19.12.

Ruled out on DamagedHelmet: a 512 specular cube with 256 samples (+0.02 dB), and looking up the specular mip linearly
in roughness (-0.5 dB). Emissive and the visor now match within noise; the remaining error is high-frequency detail.

Per scenario, 55 improved by more than 0.1 dB and 7 lost. The losses are geometry mismatches in the Cycles goldens,
where being closer in shade costs over white: SimpleMorph and AnimatedTriangle (+1.2 and +1.1 dB; Blender shows other
morph weights and animation poses), RecursiveSkeletons, AnimatedMorphCube, BoxVertexColors (Blender drops vertex
colours), DirectionalLightTest and InterpolationTest.

Largest remaining gaps against the median of Babylon.js, model-viewer, the Sample Viewer and Filament (dB):
IridescentDishWithOlives +2.5 and IridescenceSuzanne +1.8 (the Cycles goldens show no thin-film colour),
SciFiHelmet +2.3 (Cycles darkens creases with ray-traced occlusion; Filament is closest), SimpleMorph +2.3 and
AnimatedTriangle +2.1 (geometry, above), GlassHurricaneCandleHolder +1.4.

Before M9: C15e (material coverage) moved the mean from -17.05 to -17.63 dB on 85 scenarios, and the preset moved from
no tone mapping (-16.85) to ACES at 1/0.6. The anisotropy scenes and IridescenceMetallicSpheres score lower than the
path tracers' because the Cycles goldens show almost no anisotropy and no thin-film colour, while we follow the
specification (Babylon.js scores alike).

## Per scenario

| Scenario | sufficit-graphics | babylon | model-viewer | gltf-sample-viewer | filament | three-gpu-pathtracer | stellar | vray |
|---|---|---|---|---|---|---|---|---|
| DirectionalLightTest | -20.61 | -21.03 | -21.02 | -21.38 | -21.44 | -23.47 |  | -21.21 |
| khronos-ABeautifulGame | -15.73 | -16.75 | -16.64 | -15.63 | -16.62 | -21.67 | -27.24 |  |
| khronos-AlphaBlendModeTest | -13.36 | -13.00 | -13.41 | -13.43 | -13.36 | -13.51 |  | -13.52 |
| khronos-AnimatedCube | -15.42 | -15.39 | -15.16 | -15.40 | -15.86 | -15.25 |  | -15.39 |
| khronos-AnimatedMorphCube | -24.71 | -25.34 | -24.29 | -24.74 | -26.32 | -24.51 |  | -26.04 |
| khronos-AnimatedTriangle | -14.20 | -16.31 | -15.79 | -16.24 | -16.39 |  |  | -10.76 |
| khronos-AnisotropyBarnLamp | -9.59 | -8.99 |  | -9.45 | -10.14 |  |  |  |
| khronos-AnisotropyRotationTest | -13.31 | -13.48 | -13.00 | -14.95 | -15.79 |  |  |  |
| khronos-AnisotropyStrengthTest | -15.47 | -15.49 | -15.32 | -17.42 | -17.06 |  |  |  |
| khronos-AntiqueCamera | -12.35 | -12.06 | -13.20 | -12.08 | -14.02 | -16.54 | -25.19 | -18.67 |
| khronos-AttenuationTest | -20.19 | -19.27 | -20.84 | -20.43 | -19.66 | -20.34 | -21.96 |  |
| khronos-Avocado | -25.69 | -24.34 | -26.74 | -26.06 | -25.16 | -23.47 | -32.66 | -23.17 |
| khronos-BarramundiFish | -13.97 | -14.84 | -14.73 | -13.65 | -14.84 | -21.90 | -27.65 | -18.98 |
| khronos-BoomBox | -16.33 | -14.92 | -16.51 | -15.94 | -17.28 | -14.15 | -15.78 | -19.06 |
| khronos-BoomBoxWithAxes | -14.71 | -14.85 | -15.67 | -14.26 | -16.56 | -14.84 |  | -19.24 |
| khronos-Box | -25.08 | -26.09 | -19.03 | -24.49 | -26.96 | -21.78 |  | -23.30 |
| khronos-BoxAnimated | -4.66 | -4.56 | -4.56 | -4.77 | -4.80 | -4.85 |  | -4.67 |
| khronos-BoxInterleaved | -22.36 | -20.88 | -19.69 | -22.29 | -20.92 |  |  | -18.12 |
| khronos-BoxTextured | -32.73 | -23.95 | -24.29 | -22.50 | -30.55 | -23.35 |  | -30.79 |
| khronos-BoxTexturedNonPowerOfTwo | -32.72 | -29.91 | -24.29 | -30.25 | -30.55 | -22.52 |  | -30.78 |
| khronos-BoxVertexColors | -12.08 | -9.18 | -10.37 | -9.47 | -11.10 | -8.03 |  | -18.92 |
| khronos-BrainStem | -5.50 | -5.68 | -5.11 | -5.48 | -6.67 | -3.78 |  | -4.13 |
| khronos-CesiumMan | -20.28 | -20.00 | -19.47 | -20.55 | -20.87 | -20.69 | -32.34 | -24.13 |
| khronos-CesiumMilkTruck | -20.44 | -20.74 | -20.59 | -20.83 | -19.76 | -20.83 | -24.36 | -20.45 |
| khronos-ClearCoatCarPaint | -24.84 | -25.18 | -22.75 | -18.25 | -25.74 | -20.94 |  |  |
| khronos-ClearCoatTest | -10.56 | -11.91 | -10.72 | -10.39 | -11.34 | -13.41 | -16.54 | -16.15 |
| khronos-Corset | -19.12 | -19.62 | -19.81 | -18.51 | -21.68 | -21.85 | -21.08 | -21.68 |
| khronos-Cube | -32.09 | -27.09 | -26.25 | -30.71 | -28.24 | -24.52 | -36.28 | -28.85 |
| khronos-DamagedHelmet | -15.54 | -15.57 | -16.26 | -15.14 | -15.36 | -15.54 | -16.96 | -20.89 |
| khronos-DragonAttenuation | -12.40 | -12.57 | -12.58 | -12.47 | -12.43 | -17.16 | -23.24 |  |
| khronos-Duck | -24.24 | -23.80 | -22.79 | -24.43 | -24.20 | -23.26 | -35.50 | -27.31 |
| khronos-EmissiveStrengthTest | -15.36 | -15.08 | -14.67 | -15.43 | -15.20 | -20.02 | -18.65 | -27.70 |
| khronos-EnvironmentTest | -16.95 | -16.85 | -16.58 | -17.12 | -18.81 | -16.12 |  | -12.97 |
| khronos-FlightHelmet | -13.62 | -14.09 | -12.29 | -13.10 | -15.25 | -19.04 | -28.10 | -21.61 |
| khronos-Fox | -21.70 | -18.28 | -23.53 | -20.90 | -23.57 | -21.69 |  | -Infinity |
| khronos-GlamVelvetSofa | -16.47 | -16.75 | -18.89 | -15.52 | -16.60 | -19.20 | -29.79 |  |
| khronos-GlassHurricaneCandleHolder | -7.55 | -7.78 | -8.92 | -8.94 | -9.54 | -14.03 |  |  |
| khronos-GlassVaseFlowers | -10.26 | -10.16 | -7.02 | -9.68 | -10.98 | -8.80 |  |  |
| khronos-InterpolationTest | -17.46 | -17.49 | -16.91 | -17.80 | -17.98 | -17.46 |  | -17.57 |
| khronos-IridescenceDielectricSpheres | -19.17 | -18.61 | -18.52 | -18.89 | -18.33 | -19.19 |  |  |
| khronos-IridescenceLamp | -12.87 | -13.03 | -13.27 | -13.33 | -13.06 |  |  |  |
| khronos-IridescenceMetallicSpheres | -11.90 | -11.77 | -11.90 | -12.74 | -13.42 | -13.72 |  |  |
| khronos-IridescenceSuzanne | -13.00 | -14.36 | -14.86 | -15.18 | -14.63 |  |  |  |
| khronos-IridescentDishWithOlives | -9.47 |  | -12.27 | -11.74 | -12.01 | -14.16 | -20.23 |  |
| khronos-Lantern | -18.38 | -19.23 | -19.21 | -17.43 | -20.11 | -20.86 | -19.75 | -20.59 |
| khronos-LightsPunctualLamp | -11.64 | -12.63 | -11.47 | -11.44 | -12.00 | -12.05 | -11.70 | -9.11 |
| khronos-MaterialsVariantsShoe | -21.03 | -20.06 | -19.45 | -20.56 | -22.13 | -19.59 | -30.42 |  |
| khronos-MetalRoughSpheres | -18.95 | -17.93 | -18.43 | -19.23 | -19.03 | -20.26 | -28.74 | -26.63 |
| khronos-MetalRoughSpheres-HDR | -12.88 | -13.39 | -12.25 | -12.92 | -12.85 | -13.86 | -23.11 | -24.89 |
| khronos-MetalRoughSpheresNoTextures | -15.19 | -14.03 | -14.96 | -15.29 | -14.99 | -15.38 |  | -16.18 |
| khronos-MorphPrimitivesTest | -23.98 | -23.89 | -19.04 | -23.31 | -24.60 | -22.04 |  | -21.31 |
| khronos-MorphStressTest | -13.46 | -13.24 | -12.45 | -13.33 | -14.56 | -20.15 |  | -22.09 |
| khronos-MosquitoInAmber | -16.73 | -17.04 | -17.37 | -17.48 | -17.89 | -16.19 | -17.96 |  |
| khronos-MultiUVTest | -30.51 | -23.43 | -32.48 | -30.92 | -26.72 |  |  | -11.57 |
| khronos-NegativeScaleTest | -14.06 | -15.09 | -15.29 | -15.18 | -15.17 | -17.14 |  |  |
| khronos-NormalTangentMirrorTest | -15.51 | -12.32 | -16.22 | -15.53 | -16.55 |  |  | -17.36 |
| khronos-NormalTangentTest | -16.73 | -13.94 | -17.47 | -16.84 | -18.00 |  |  | -17.04 |
| khronos-OrientationTest | -17.90 | -18.24 | -17.40 | -17.69 | -17.81 | -22.39 |  | -26.72 |
| khronos-RecursiveSkeletons | -12.71 | -10.80 | -13.65 | -12.04 | -6.56 | -7.36 |  | -5.15 |
| khronos-RiggedFigure | -22.58 | -21.79 | -22.41 | -22.89 | -23.23 | -20.90 |  | -25.59 |
| khronos-RiggedSimple | -31.42 | -30.44 | -25.35 | -31.05 | -28.49 | -21.06 |  | -26.19 |
| khronos-SciFiHelmet | -16.10 | -18.85 | -17.91 | -14.78 | -19.30 | -22.36 | -25.36 | -19.91 |
| khronos-SheenChair | -18.15 | -17.82 | -16.94 | -17.75 | -18.42 | -19.50 | -25.66 |  |
| khronos-SheenCloth | -19.49 | -19.55 | -18.14 | -17.32 | -19.91 | -20.89 | -22.79 | -19.86 |
| khronos-SimpleMeshes | -30.85 | -19.95 | -25.31 | -22.58 | -23.96 |  |  | -18.15 |
| khronos-SimpleMorph | -12.40 | -14.84 | -14.01 | -14.49 | -16.56 |  |  | -17.98 |
| khronos-SimpleSkin | -33.73 | -20.10 | -25.00 | -22.76 | -22.80 |  |  | -18.14 |
| khronos-SimpleSparseAccessor | -31.79 | -20.32 | -25.24 | -22.67 | -23.28 |  |  | -18.15 |
| khronos-SpecGlossVsMetalRough | -15.87 | -14.61 | -7.13 | -15.33 | -16.40 |  |  | -20.00 |
| khronos-SpecularTest | -14.25 | -14.63 | -14.35 | -14.46 | -13.10 | -19.88 |  |  |
| khronos-Sponza | -6.20 | -6.25 | -6.08 | -6.39 | -6.12 |  |  | -37.45 |
| khronos-Suzanne | -13.97 | -14.03 | -14.73 | -13.49 | -14.60 | -21.96 | -33.67 | -22.41 |
| khronos-TextureCoordinateTest | -24.28 | -20.31 | -24.98 | -24.37 | -23.12 | -22.93 |  | -24.47 |
| khronos-TextureEncodingTest | -23.38 | -22.28 | -22.00 | -23.04 | -21.94 | -21.38 |  | -14.99 |
| khronos-TextureLinearInterpolationTest | -15.98 | -15.83 | -16.15 | -15.84 | -16.25 | -15.81 |  | -15.04 |
| khronos-TextureSettingsTest | -18.36 | -18.22 | -18.45 | -18.39 | -18.16 | -14.41 |  | -15.67 |
| khronos-TextureTransformMultiTest | -13.87 | -14.20 | -14.16 | -14.03 | -13.97 |  |  |  |
| khronos-TextureTransformTest | -25.77 | -26.47 | -26.46 | -26.03 | -25.31 | -8.14 |  | -7.26 |
| khronos-ToyCar | -13.85 | -13.41 | -11.87 | -14.47 | -14.03 | -12.94 | -17.82 | -16.69 |
| khronos-TransmissionRoughnessTest | -18.04 | -17.47 | -18.02 | -18.10 | -17.53 |  | -17.50 |  |
| khronos-TransmissionTest | -14.77 | -15.03 | -14.60 | -15.06 | -15.24 |  | -16.29 |  |
| khronos-Triangle | -33.42 | -23.17 | -25.48 | -24.00 | -23.04 |  |  | -18.14 |
| khronos-TriangleWithoutIndices | -33.42 | -23.17 | -25.48 | -24.00 | -23.04 |  |  | -Infinity |
| khronos-TwoSidedPlane | -22.34 | -22.26 | -18.61 | -21.83 | -23.15 | -21.46 |  | -27.02 |
| khronos-UnlitTest | -31.68 | -31.92 | -19.85 | -19.85 | -31.22 |  |  |  |
| khronos-VertexColorTest | -24.85 | -25.73 | -25.27 | -24.86 | -24.67 | -24.77 |  | -22.30 |
