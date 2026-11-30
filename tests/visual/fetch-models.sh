#!/bin/bash
# Purpose: download the Khronos sample models used by the visual scenarios into the published viewer (not committed).
# Usage: tests/visual/fetch-models.sh <publish/wwwroot>
# Last modified: 2026-11-29
set -euo pipefail
target="$1/models"
mkdir -p "$target"
for model in DamagedHelmet ClearCoatCarPaint AlphaBlendModeTest DispersionTest; do
  [ -f "$target/$model.glb" ] || curl -sfL -o "$target/$model.glb" \
    "https://raw.githubusercontent.com/KhronosGroup/glTF-Sample-Assets/main/Models/$model/glTF-Binary/$model.glb"
done
ls -la "$target"
