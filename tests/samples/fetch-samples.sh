#!/bin/bash
# Purpose: download the freely licensed third-party samples used by the Draco and FBX/USD conversion tests (not committed).
#   - Khronos glTF-Sample-Assets: the glTF-Draco and plain glTF variants of every model that has a Draco variant
#     (each model's own licence, listed in its README; mostly CC-BY 4.0 and CC0).
#   - Khronos ChronographWatch (CC-BY 4.0) in its glTF, glTF-KTX-BasisU and glTF-WEBP variants: native KTX2 and WebP textures.
#   - Khronos KHR_materials_variants models as GLB: MaterialsVariantsShoe, GlamVelvetSofa, SheenChair, DragonAttenuation.
#   - Khronos KHR_materials_diffuse_transmission and EXT_mesh_gpu_instancing models as GLB: DiffuseTransmissionTest,
#     DiffuseTransmissionTeacup, DiffuseTransmissionPlant, SimpleInstancing.
#   - assimp test models (BSD-3-Clause, test/models only, not models-nonbsd): FBX files.
#   - usd-wg/assets (Apache-2.0): USD, USDA and USDZ files.
# Usage: tests/samples/fetch-samples.sh [destination]   (default: tests/samples/downloads; the tests also read SUFFICIT_GRAPHICS_SAMPLES)
#   GITHUB_TOKEN, when set, authenticates the GitHub contents API calls (unauthenticated calls are limited to 60 an hour).
# Last modified: 2026-11-30 (diffuse transmission and instancing samples)
set -euo pipefail
dest="${1:-$(dirname "$0")/downloads}"
mkdir -p "$dest"
# Each file is written under a temporary name and renamed, so an interrupted run never leaves a truncated sample.
fetch() { [ -s "$2" ] || { mkdir -p "$(dirname "$2")"; curl -sSfL -o "$2.part" "$1" && mv "$2.part" "$2"; }; }
auth=()
[ -n "${GITHUB_TOKEN:-}" ] && auth=(-H "Authorization: Bearer $GITHUB_TOKEN")
api() { curl -sSfL ${auth[@]+"${auth[@]}"} "$1"; }

khronos=https://raw.githubusercontent.com/KhronosGroup/glTF-Sample-Assets/main/Models
draco_models="Avocado BarramundiFish BoomBox Box BrainStem CesiumMan CesiumMilkTruck Corset Duck Lantern MorphPrimitivesTest RiggedFigure RiggedSimple SunglassesKhronos VirtualCity WaterBottle"
for model in $draco_models; do
  for variant in glTF-Draco glTF; do
    # The directory listing comes from the GitHub contents API (unauthenticated calls are rate limited).
    api "https://api.github.com/repos/KhronosGroup/glTF-Sample-Assets/contents/Models/$model/$variant" |
      grep -o '"name": *"[^"]*"' | sed 's/.*"\([^"]*\)"$/\1/' | while read -r file; do
        fetch "$khronos/$model/$variant/$file" "$dest/khronos/$model/$variant/$file"
      done
  done
done

# Texture formats: the same model with PNG/JPEG, KTX2 (ETC1S and UASTC with Zstandard) and WebP textures.
for variant in glTF glTF-KTX-BasisU glTF-WEBP; do
  api "https://api.github.com/repos/KhronosGroup/glTF-Sample-Assets/contents/Models/ChronographWatch/$variant" |
    grep -o '"name": *"[^"]*"' | sed 's/.*"\([^"]*\)"$/\1/' | while read -r file; do
      fetch "$khronos/ChronographWatch/$variant/$file" "$dest/khronos/ChronographWatch/$variant/$file"
    done
done

# Material variants (configurators), diffuse transmission and GPU instancing: one GLB each.
for model in MaterialsVariantsShoe GlamVelvetSofa SheenChair DragonAttenuation DiffuseTransmissionTest DiffuseTransmissionTeacup \
  DiffuseTransmissionPlant SimpleInstancing; do
  fetch "$khronos/$model/glTF-Binary/$model.glb" "$dest/khronos/$model/glTF-Binary/$model.glb"
done

assimp=https://raw.githubusercontent.com/assimp/assimp/master/test/models/FBX
for file in box.fbx spider.fbx phong_cube.fbx animation_with_skeleton.fbx; do
  fetch "$assimp/$file" "$dest/fbx/$file"
done

usdwg=https://raw.githubusercontent.com/usd-wg/assets/main
for file in test_assets/USDZ/BoxAnimated/BoxAnimated.usdz test_assets/USDZ/CesiumMan/CesiumMan.usdz \
  full_assets/Teapot/geo/UtahTeapot.usd test_assets/AlphaBlendModeTest/AlphaBlendModeTest.usd; do
  fetch "$usdwg/$file" "$dest/usd/$(basename "$file")"
done
find "$dest" -type f | wc -l
