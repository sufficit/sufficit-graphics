// Purpose: visual regression tests for the published Sufficit.Graphics viewer. Renders fixed, deterministic scenarios in
//          headless Chrome (SwiftShader WebGPU), compares each canvas with tests/visual/goldens/<name>.png and fails on
//          regressions. Writes actual and diff images plus a Markdown summary. --worker renders every scenario in the
//          viewer's rendering worker (worker=1: a .NET runtime without Blazor in a dedicated worker, drawing on a transferred
//          OffscreenCanvas) and compares it with the same goldens.
// Usage: node run.mjs <publish/wwwroot> [--update] [--worker] [--only <name>] [--out <dir>]
//        (CHROME=<path> overrides /usr/bin/google-chrome; set TMPDIR to keep the browser profile out of /tmp)
// Last modified: 2026-12-02 (--worker, --only); was 2026-11-30 (resize round trip, validation warnings fail)
import { createServer } from "node:http";
import { readFile, writeFile, mkdir, appendFile } from "node:fs/promises";
import { existsSync, readFileSync } from "node:fs";
import { extname, join, resolve, dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { chromium } from "playwright-core";
import { PNG } from "pngjs";

const here = dirname(fileURLToPath(import.meta.url));
const args = process.argv.slice(2);
const root = resolve(args[0] ?? "publish/wwwroot");
const update = args.includes("--update");
const worker = args.includes("--worker");
const only = args.includes("--only") ? args[args.indexOf("--only") + 1] : null;
const out = resolve(args.includes("--out") ? args[args.indexOf("--out") + 1] : join(here, worker ? "output-worker" : "output"));
const scenarios = JSON.parse(readFileSync(join(here, "scenarios.json"), "utf8")).filter((s) => !only || s.name === only);
// The worker path never writes goldens: it must match the main thread's.
if (worker && update) throw new Error("--update writes goldens from the main thread only.");
// Tolerances: mean absolute difference per channel (0..255) and share of pixels off by more than 24 levels.
const MAX_MEAN = 2.5, MAX_BAD = 0.02;

const types = { ".html": "text/html", ".js": "text/javascript", ".mjs": "text/javascript", ".wasm": "application/wasm", ".json": "application/json",
  ".css": "text/css", ".dat": "application/octet-stream", ".glb": "model/gltf-binary", ".png": "image/png", ".hdr": "application/octet-stream" };
const server = createServer(async (request, response) => {
  const path = decodeURIComponent(new URL(request.url, "http://x").pathname);
  let file = join(root, path === "/" ? "index.html" : path);
  if (!existsSync(file)) file = join(root, "index.html");
  try {
    response.writeHead(200, { "content-type": types[extname(file)] ?? "application/octet-stream" });
    response.end(await readFile(file));
  } catch { response.writeHead(404); response.end(); }
}).listen(0, "127.0.0.1");
await new Promise((ok) => server.once("listening", ok));
const base = `http://127.0.0.1:${server.address().port}/`;

const browser = await chromium.launch({ executablePath: process.env.CHROME ?? "/usr/bin/google-chrome", args: [
  "--enable-unsafe-webgpu", "--enable-features=Vulkan", "--use-vulkan=swiftshader", "--use-webgpu-adapter=swiftshader",
  "--use-angle=swiftshader", "--enable-unsafe-swiftshader"] });
await mkdir(out, { recursive: true });
const rows = [];
let failures = 0;
for (const scenario of scenarios) {
  const page = await browser.newPage({ viewport: { width: 640, height: 520 } });
  const errors = [];
  page.on("pageerror", (e) => errors.push(String(e)));
  // WebGPU validation messages arrive as warnings; they are failures too (a destroyed texture in a submit, 2026-11-30).
  page.on("console", (m) => {
    const text = m.text();
    if ((m.type() === "error" && !text.includes("404")) || /WebGPU validation error|Destroyed texture|Destroyed buffer/.test(text)) errors.push(text);
  });
  await page.goto(`${base}?${scenario.query}${worker ? "&worker=1" : ""}`);
  await page.waitForFunction(() => /fps/.test(document.querySelector(".status")?.textContent ?? ""), null, { timeout: 240000 });
  // Resize and restore before capturing: every resource rebuilt on resize must also leave no stale bind group behind.
  await page.setViewportSize({ width: 700, height: 560 });
  await page.waitForTimeout(1500);
  await page.setViewportSize({ width: 640, height: 520 });
  await page.waitForTimeout(4000);
  const status = (await page.textContent(".status")) ?? "";
  // Clip the page instead of an element screenshot: slow CI frames (SwiftShader) never satisfy the stability wait.
  const box = await page.locator("canvas").boundingBox();
  const [left, top] = [Math.floor(box.x), Math.floor(box.y)];
  const clip = { x: left, y: top, width: Math.ceil(box.x + box.width) - left, height: Math.ceil(box.y + box.height) - top };
  const shot = PNG.sync.read(await page.screenshot({ clip, timeout: 180000 }));
  await page.close();
  await writeFile(join(out, `${scenario.name}.png`), PNG.sync.write(shot));
  const goldenPath = join(here, "goldens", `${scenario.name}.png`);
  if (update || !existsSync(goldenPath)) {
    await writeFile(goldenPath, PNG.sync.write(shot));
    rows.push(`| ${scenario.name} | golden written | | |`);
    continue;
  }
  const golden = PNG.sync.read(await readFile(goldenPath));
  let mean = Infinity, bad = 1;
  if (golden.width === shot.width && golden.height === shot.height) {
    const diff = new PNG({ width: shot.width, height: shot.height });
    let total = 0, off = 0;
    for (let i = 0; i < shot.data.length; i += 4) {
      const d = Math.max(Math.abs(shot.data[i] - golden.data[i]), Math.abs(shot.data[i + 1] - golden.data[i + 1]), Math.abs(shot.data[i + 2] - golden.data[i + 2]));
      total += (Math.abs(shot.data[i] - golden.data[i]) + Math.abs(shot.data[i + 1] - golden.data[i + 1]) + Math.abs(shot.data[i + 2] - golden.data[i + 2])) / 3;
      if (d > 24) off++;
      diff.data[i] = Math.min(255, d * 8); diff.data[i + 1] = 0; diff.data[i + 2] = 0; diff.data[i + 3] = 255;
    }
    mean = total / (shot.data.length / 4);
    bad = off / (shot.data.length / 4);
    await writeFile(join(out, `${scenario.name}.diff.png`), PNG.sync.write(diff));
  }
  const pass = mean <= MAX_MEAN && bad <= MAX_BAD && errors.length === 0;
  if (!pass) failures++;
  rows.push(`| ${scenario.name} | ${pass ? "pass" : "**FAIL**"} | ${mean.toFixed(2)} | ${(bad * 100).toFixed(2)}% ${errors.length ? `(${errors.length} page errors)` : ""} |`);
  console.log(`${pass ? "PASS" : "FAIL"} ${scenario.name}: mean ${mean.toFixed(2)}, off ${(bad * 100).toFixed(2)}%, ${status.slice(0, 90)}`);
  for (const e of errors.slice(0, 3)) console.log(`  page error: ${e.slice(0, 200)}`);
}
await browser.close();
server.close();
const summary = `### Visual regression${worker ? " (rendering worker, worker=1)" : ""}\n\n| Scenario | Result | Mean diff | Pixels off |\n|---|---|---|---|\n${rows.join("\n")}\n`;
await writeFile(join(out, "summary.md"), summary);
if (process.env.GITHUB_STEP_SUMMARY) await appendFile(process.env.GITHUB_STEP_SUMMARY, summary);
console.log(summary);
process.exit(failures ? 1 : 0);
