# Updating the Khronos generator submission

[Khronos generator PR 6](https://github.com/KhronosGroup/glTF-Render-Fidelity-Generator/pull/6)
originally submitted 86 PNG images. Its branch at `0609353` conflicted with the upstream configuration after the generator
adopted WebP, changed its command adapter and expanded to 173 scenarios. The previously reported fidelity scores
refer to the earlier generator revision.

A local merge with upstream `21b24a1` adapted the command to the new generator, reconciled its configuration and
converted all 86 existing images to lossless WebP. The SHA-256 of each decoded RGBA buffer matched its PNG source.
A new Chrome render of Box matched the original in all 9,437,184 RGBA bytes. The generator's dry run compared
DamagedHelmet. The full 173-scenario suite was not run. The refresh adds no scenario exclusions. The earlier JPEG
environment exclusion remains. The generator reports missing candidate images for the 86 newly added scenarios.
[Generator comparison code](https://github.com/KhronosGroup/glTF-Render-Fidelity-Generator/blob/21b24a12c7299790993a1afe1ec1a069b91faa61/src/artifact-creator.ts#L111-L150)

The review archive `khronos-pr6-webp-review-eb162d3.tar.gz` includes the local merge, diffs, instructions and LFS
objects. The archive SHA-256 is `deb6de1a99179ebf3f68e451e3e826406206435cb841710be774f612c8d2a2e0`. Restoring it
in another checkout recovered merge `eb162d30e0d1dece2b14435de6448f9a2aee5610` and verified all 86 LFS objects.
The contributor confirmed review of the AI-assisted changes under the upstream terms and authorized submission.
A fast-forward push updated PR 6 to the [reviewed merge](https://github.com/KhronosGroup/glTF-Render-Fidelity-Generator/pull/6/commits/eb162d30e0d1dece2b14435de6448f9a2aee5610).
A Git LFS fetch into an empty cache retrieved all 86 files (84 distinct objects). Their SHA-256 digests matched the
manifest. GitHub reported the open PR could merge, and its CLA check passed. Website registration follows the upstream merge.
[Upstream contribution terms](https://github.com/KhronosGroup/glTF-Render-Fidelity-Generator/blob/21b24a12c7299790993a1afe1ec1a069b91faa61/CONTRIBUTING.md#ai-assisted-contributions)
