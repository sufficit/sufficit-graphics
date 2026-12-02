// Purpose: measure the published Sufficit.Graphics viewer on a real GPU (or SwiftShader for comparison). Loads each
//          scenario in headless Chrome, waits for the frame rate to settle, reads the viewer status line (adapter,
//          frames per second, draws, C# and JS milliseconds per frame, GPU milliseconds per pass from timestamp
//          queries) and prints a Markdown table. Optionally clicks the centre of the canvas to check picking.
//          --precise adds --enable-webgpu-developer-features, so Chrome does not round timestamps to 100 µs.
//          The "page busy" column is the share of wall time the page's main thread spent in tasks while measuring (CDP
//          Performance.getMetrics TaskDuration); --worker renders every scenario in the viewer's rendering worker (worker=1).
// Usage: node tools/bench/gpu-bench.mjs <publish/wwwroot> [--gpu real|swiftshader] [--uncapped] [--precise] [--worker] [--seconds N] [--shots <dir>]
//        [--only <text>] (scenarios whose name contains the text; the crowd and meadow scenarios run only when asked)
//        [--query <viewer query>]... (measure these queries instead of the built-in scenarios)
//        (CHROME=<path> overrides /usr/bin/google-chrome; playwright-core is taken from tests/visual/node_modules,
//        so run `npm ci --prefix tests/visual` first; DamagedHelmet needs tests/visual/fetch-models.sh <wwwroot>)
// Last modified: 2026-12-02 (page main-thread busy time, --worker); was 2026-12-01 (crowd and meadow scenarios, --only, --query)
import { createServer } from "node:http";
import { readFile } from "node:fs/promises";
import { existsSync } from "node:fs";
import { extname, join, resolve, dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { createRequire } from "node:module";

const here = dirname(fileURLToPath(import.meta.url));
const { chromium } = createRequire(join(here, "../../tests/visual/package.json"))("playwright-core");
const args = process.argv.slice(2);
const option = (name, fallback) => (args.includes(name) ? args[args.indexOf(name) + 1] : fallback);
const root = resolve(args[0] ?? "publish/wwwroot");
const gpu = option("--gpu", "real");
const seconds = Number(option("--seconds", "8"));
const shots = option("--shots", null);
const worker = args.includes("--worker");

const scenarios = [
  { name: "forest (2,000 trees)", query: "demo=forest&count=2000&wind=0", click: true },
  { name: "forest with wind", query: "demo=forest&count=2000" },
  { name: "lake", query: "demo=lake" },
  { name: "night", query: "demo=night" },
  { name: "lights (104 moving lights, clustered)", query: "demo=lights" },
  { name: "lights (260 moving lights, clustered)", query: "demo=lights&count=256" },
  { name: "live (scene edited every 250 ms)", query: "demo=live", click: true },
  { name: "DamagedHelmet", query: "model=models/DamagedHelmet.glb", model: "models/DamagedHelmet.glb", click: true },
  // C28: skinned characters as one crowd (instanced skinning, poses in C#) or as one node hierarchy each.
  ...[50, 200, 500].map((n) => ({ name: `crowd ${n}`, query: `demo=crowd&count=${n}`, optional: true })),
  ...[50, 200, 500].map((n) => ({ name: `crowd ${n} as nodes`, query: `demo=crowd&count=${n}&nodes=1`, optional: true })),
  // C29: grass clumps culled on the GPU (compute pass, indirect draws) and, for comparison, on the CPU.
  ...[100_000, 300_000, 1_000_000].map((n) => ({ name: `meadow ${n}`, query: `demo=meadow&count=${n}&radius=30&fov=50&elev=20&azim=40`, optional: true })),
  { name: "meadow 1000000 with wind", query: "demo=meadow&count=1000000&wind=5&radius=30&fov=50&elev=20&azim=40", optional: true },
  ...[100_000, 300_000].map((n) => ({ name: `meadow ${n} on the CPU`, query: `demo=meadow&count=${n}&culling=cpu&radius=30&fov=50&elev=20&azim=40`, optional: true }))];
const only = option("--only", null);
// --query <viewer query> (repeatable): measure these instead of the built-in scenarios (A/B of an option, a new demo).
const queries = args.flatMap((arg, i) => (arg === "--query" && args[i + 1] ? [args[i + 1]] : []));
if (queries.length) scenarios.splice(0, scenarios.length, ...queries.map((query) => ({ name: query, query })));

const types = { ".html": "text/html", ".js": "text/javascript", ".mjs": "text/javascript", ".wasm": "application/wasm", ".json": "application/json",
  ".css": "text/css", ".glb": "model/gltf-binary", ".png": "image/png" };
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

const flags = gpu === "swiftshader"
  ? ["--enable-unsafe-webgpu", "--enable-features=Vulkan", "--use-vulkan=swiftshader", "--use-webgpu-adapter=swiftshader", "--use-angle=swiftshader", "--enable-unsafe-swiftshader"]
  // Native Vulkan must be asked for explicitly: without --use-vulkan=native Chrome draws through the GPU but hands
  // WebGPU the SwiftShader adapter on NVIDIA. Headless has no window surface, hence --disable-vulkan-surface.
  : ["--enable-unsafe-webgpu", "--enable-features=Vulkan", "--use-vulkan=native", "--use-angle=vulkan", "--disable-vulkan-surface", "--ignore-gpu-blocklist"];
// Without these the frame rate stops at the display refresh rate and only the C#/JS times are informative.
if (args.includes("--uncapped")) flags.push("--disable-gpu-vsync", "--disable-frame-rate-limit");
if (args.includes("--precise")) flags.push("--enable-webgpu-developer-features");
const browser = await chromium.launch({ executablePath: process.env.CHROME ?? "/usr/bin/google-chrome", args: flags });

const number = (status, pattern) => Number(status.match(pattern)?.[1] ?? NaN);
const rows = [];
let failed = false;
for (const scenario of scenarios) {
  if (only ? !scenario.name.includes(only) : scenario.optional) continue;
  if (scenario.model && !existsSync(join(root, scenario.model))) { rows.push(`| ${scenario.name} | skipped: ${scenario.model} is missing | | | | | | | | | |`); continue; }
  const page = await browser.newPage({ viewport: { width: 1280, height: 720 } });
  const errors = [];
  page.on("pageerror", (e) => errors.push(String(e)));
  page.on("console", (m) => { if (m.type() === "error" && !m.text().includes("404")) errors.push(m.text()); });
  await page.goto(`${base}?${scenario.query}${worker ? "&worker=1" : ""}`);
  await page.waitForFunction(() => /fps/.test(document.querySelector(".status")?.textContent ?? ""), null, { timeout: 240000 });
  // The page's main thread: time spent in tasks over the measuring window (the worker's thread is not part of it).
  const cdp = await page.context().newCDPSession(page);
  await cdp.send("Performance.enable");
  const metric = async () => Object.fromEntries((await cdp.send("Performance.getMetrics")).metrics.map((m) => [m.name, m.value]));
  const before = await metric();
  await page.waitForTimeout(seconds * 1000);
  const after = await metric();
  const busy = (100 * (after.TaskDuration - before.TaskDuration) / (after.Timestamp - before.Timestamp)).toFixed(1);
  let status = (await page.textContent(".status")) ?? "";
  let picked = "";
  if (scenario.click) {
    const box = await page.locator("canvas").boundingBox();
    await page.mouse.click(box.x + box.width / 2, box.y + box.height / 2);
    await page.waitForFunction(() => /picked/.test(document.querySelector(".status")?.textContent ?? ""), null, { timeout: 5000 }).catch(() => {});
    picked = ((await page.textContent(".status")) ?? "").match(/picked (.*)$/)?.[1] ?? "nothing";
  }
  if (shots) await page.screenshot({ path: join(shots, `${scenario.query.replace(/[^a-z0-9]+/gi, "-")}.png`) });
  await page.close();
  const adapter = status.match(/WebGPU \(([^)]*)\)/)?.[1] ?? (!status.includes("WebGPU (") ? "no WebGPU adapter" : "?");
  if (errors.length || adapter === "no WebGPU adapter") failed = true;
  rows.push(`| ${scenario.name} | ${adapter} | ${number(status, /fps (\d+)/)} | ${number(status, /(\d+) draws/)} | ${number(status, /(\d+) instances/)} | ` +
    `${number(status, /C# ([\d.]+) ms/)} | ${number(status, /JS ([\d.]+) ms/)} | ${status.match(/GPU ([\d.]+) ms/)?.[1] ?? "n/a"} | ` +
    `${status.match(/GPU [\d.]+ ms \(([^)]*)\)/)?.[1] ?? ""} | ${busy}% | ${picked}${errors.length ? ` errors: ${errors.slice(0, 2).join("; ")}` : ""} |`);
}
await browser.close();
server.close();
console.log(`| Scenario${worker ? " (worker=1)" : ""} | Adapter | fps | Draws | Instances | C# ms | JS ms | GPU ms | GPU per pass | Page busy | Pick at the centre |`);
console.log("|---|---|---|---|---|---|---|---|---|---|---|");
console.log(rows.join("\n"));
process.exit(failed ? 1 : 0);
