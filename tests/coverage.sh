#!/bin/bash
# Purpose: run one test tier with coverlet and summarise the line and branch coverage per assembly (ReportGenerator).
# Usage: tests/coverage.sh [tier] [configuration] [output dir]
#   tier: unit (default), gpu, samples, all. Configuration: Debug (default) or Release. Output: TestResults/coverage.
#   Writes <output>/report/Summary.txt (printed) and SummaryGithub.md, appended to $GITHUB_STEP_SUMMARY when set.
#   Extra arguments for dotnet test go in TEST_ARGS (for example TEST_ARGS="--logger trx").
# Last modified: 2026-11-29
set -euo pipefail
cd "$(dirname "$0")/.."
tier="${1:-unit}"; configuration="${2:-Debug}"; out="${3:-TestResults/coverage}"
case "$tier" in
  unit) filter="Category!=Gpu&Category!=Samples&Category!=Blender" ;;
  gpu) filter="Category=Gpu" ;;
  samples) filter="Category=Samples|Category=Blender" ;;
  all) filter="" ;;
  *) echo "unknown tier: $tier (unit, gpu, samples, all)" >&2; exit 2 ;;
esac
rm -rf "$out"
# shellcheck disable=SC2086
dotnet test tests/Sufficit.Graphics.Tests -c "$configuration" ${filter:+--filter "$filter"} \
  --settings tests/coverage.runsettings --collect "XPlat Code Coverage" --results-directory "$out/raw" ${TEST_ARGS:-}
dotnet tool restore > /dev/null
dotnet reportgenerator "-reports:$out/raw/*/coverage.cobertura.xml" "-targetdir:$out/report" \
  "-reporttypes:TextSummary;MarkdownSummaryGithub;Cobertura" "-title:Sufficit.Graphics ($tier, $configuration)" > /dev/null
cat "$out/report/Summary.txt"
if [ -n "${GITHUB_STEP_SUMMARY:-}" ]; then
  { echo "## Coverage: $tier tier ($configuration, $(uname -s))"; echo; cat "$out/report/SummaryGithub.md"; echo; } >> "$GITHUB_STEP_SUMMARY"
fi
