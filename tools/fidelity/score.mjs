// Purpose: score renderer goldens against each other with the glTF-Render-Fidelity-Generator metric (RMS of the
//          pixelmatch YIQ colour delta over the candidate's non-transparent pixels, blended over white, in dB;
//          lower is closer).
// Usage: node score.mjs <test/goldens> <candidate renderer> [reference renderer] [scenario filter]
//        Run from the generator root (pngjs resolves from there). Default reference: blender-cycles.
// Last modified: 2026-11-29
import { createRequire } from "node:module";
import { existsSync, readdirSync, readFileSync } from "node:fs";
import { join } from "node:path";

const require = createRequire(join(process.cwd(), "package.json"));
const { PNG } = require("pngjs");
const [goldens, candidate, reference = "blender-cycles", filter = ""] = process.argv.slice(2);
const others = ["blender-cycles", "babylon", "model-viewer", "gltf-sample-viewer", "filament", "three-gpu-pathtracer", "stellar", "vray"];

const blend = (c, a) => 255 + (c - 255) * a;
const yiq = (r, g, b) => [r * .29889531 + g * .58662247 + b * .11448223, r * .59597799 - g * .2741761 - b * .32180189,
  r * .21147017 - g * .52261711 + b * .31114694];
function score(candidateImage, goldenImage) {
  const a = candidateImage.data, b = goldenImage.data;
  let sum = 0, count = 0;
  for (let p = 0; p < a.length; p += 4) {
    const alpha = a[p + 3] / 255;
    if (alpha === 0) continue;
    const beta = b[p + 3] / 255;
    const [y1, i1, q1] = yiq(blend(a[p], alpha), blend(a[p + 1], alpha), blend(a[p + 2], alpha));
    const [y2, i2, q2] = yiq(blend(b[p], beta), blend(b[p + 1], beta), blend(b[p + 2], beta));
    const delta = .5053 * (y1 - y2) ** 2 + .299 * (i1 - i2) ** 2 + .1957 * (q1 - q2) ** 2;
    sum += delta * delta;
    count++;
  }
  return 10 * Math.log10(Math.sqrt(sum / Math.max(1, count)) / 35215);
}

const read = (scenario, renderer) => {
  const file = join(goldens, scenario, `${renderer}-golden.png`);
  return existsSync(file) ? PNG.sync.read(readFileSync(file)) : null;
};
const columns = others.filter((name) => name !== reference);
console.log(`| Scenario | ${candidate} | ${columns.join(" | ")} |`);
console.log(`|---|---|${columns.map(() => "---").join("|")}|`);
const totals = { [candidate]: [], ...Object.fromEntries(columns.map((name) => [name, []])) };
for (const scenario of readdirSync(goldens).filter((name) => name.includes(filter)).sort()) {
  const golden = read(scenario, reference), mine = read(scenario, candidate);
  if (golden == null || mine == null) continue;
  const cells = [candidate, ...columns].map((name) => {
    const image = name === candidate ? mine : read(scenario, name);
    if (image == null || image.width !== golden.width) return "";
    const value = score(image, golden);
    totals[name].push(value);
    return value.toFixed(2);
  });
  console.log(`| ${scenario} | ${cells.join(" | ")} |`);
}
const mean = (values) => values.length ? (values.reduce((s, v) => s + v, 0) / values.length).toFixed(2) : "";
console.log(`| mean (vs ${reference}) | ${[candidate, ...columns].map((name) => `${mean(totals[name])} (${totals[name].length})`).join(" | ")} |`);
