#!/bin/bash
# Purpose: download the Khronos sample models used by the visual scenarios into the published viewer (not committed).
# Usage: tests/visual/fetch-models.sh <publish/wwwroot>
# Last modified: 2026-12-28
set -euo pipefail
target="$1/models"
commit=6927e3f720516e33929f0361d564a2c075f4b3d2
# The mirror serves the same pinned commit when the first host refuses; the hash decides for both.
# The hashes are compared here because the macOS sha256sum has no --status option.
origin="${SUFFICIT_MODELS_ORIGIN:-https://raw.githubusercontent.com/KhronosGroup/glTF-Sample-Assets/$commit}"
mirror="https://cdn.jsdelivr.net/gh/KhronosGroup/glTF-Sample-Assets@$commit"
mkdir -p "$target"
while read -r model hash; do
  file="$target/$model.glb"
  [ -f "$file" ] && continue
  for host in "$origin" "$mirror"; do
    if curl -sSfL --retry 3 --connect-timeout 20 -o "$file.part" "$host/Models/$model/glTF-Binary/$model.glb" \
      && [ "$(sha256sum < "$file.part" | cut -d ' ' -f 1)" = "$hash" ]; then
      mv "$file.part" "$file"
      break
    fi
    echo "$model: download from $host failed" >&2
    rm -f "$file.part"
  done
  [ -f "$file" ] || { echo "$model: no host delivered the expected file" >&2; exit 1; }
done <<'MODELS'
DamagedHelmet a1e3b04de97b11de564ce6e53b95f02954a297f0008183ac63a4f5974f6b32d8
ClearCoatCarPaint 4d4b32f2ef6d341191f6b6d6834f2b192762c878cd25d44e6b4b14514cd4be93
AlphaBlendModeTest 37c3577d143071b42dd46e9d942b157837eb25c6340112171d7faecaa987b14e
DispersionTest bbac38386632b5a7a27289737963314c2f92095074dfdf0e8c0c1c25270b3e37
MODELS
ls -la "$target"
