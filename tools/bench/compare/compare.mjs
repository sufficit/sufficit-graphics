// Purpose: draw the same forest in Sufficit.Graphics, three.js and Babylon.js and compare the images and frame times.
// Usage: npm ci --prefix tools/bench/compare
//        dotnet run --project tools/Sufficit.Graphics.Cli -- convert demo:forest forest.glb
//        node tools/bench/compare/compare.mjs <viewer publish/wwwroot> <forest.glb> <output directory>
//             [--runs 5] [--frames 600] [--gpu real|swiftshader]   (CHROME=<path> picks the browser)
// Check the screenshots before reading the times. SwiftShader only proves that the pages work.
import { createServer } from "node:http";
import { mkdir, readFile, writeFile } from "node:fs/promises";
import { dirname, extname, join, resolve, sep } from "node:path";
import { fileURLToPath } from "node:url";
import { chromium } from "playwright-core";

const here = dirname(fileURLToPath(import.meta.url));
const args = process.argv.slice(2);
const option = (name, fallback) => (args.includes(name) ? args[args.indexOf(name) + 1] : fallback);
if (args.length < 3) throw new Error("usage: compare.mjs <viewer wwwroot> <forest.glb> <output directory>");
const [viewer, forest, output] = args.slice(0, 3).map((path) => resolve(path));
const runs = Number(option("--runs", 5)), frames = Number(option("--frames", 600)), gpu = option("--gpu", "real");
await mkdir(output, { recursive: true });

const types = { ".html": "text/html", ".js": "text/javascript", ".mjs": "text/javascript", ".wasm": "application/wasm",
  ".json": "application/json", ".css": "text/css", ".glb": "model/gltf-binary", ".svg": "image/svg+xml" };
const server = createServer(async (request, response) => {
  const path = decodeURIComponent(new URL(request.url, "http://x").pathname);
  const local = path.startsWith("/compare/") || path.startsWith("/node_modules/");
  const root = local ? here : viewer;
  const file = path === "/forest.glb" ? forest : join(root, path === "/" ? "index.html" : path.replace(/^\/compare\//, "/"));
  try {
    if (file !== forest && !file.startsWith(root + sep)) throw new Error("outside the root");
    const body = await readFile(file);
    response.writeHead(200, { "content-type": types[extname(file)] ?? "application/octet-stream" });
    response.end(body);
  } catch { response.writeHead(404); response.end(); }
}).listen(0, "127.0.0.1");
await new Promise((ok) => server.once("listening", ok));
const base = `http://127.0.0.1:${server.address().port}`;

// The same numbers as view.js: near and far follow from the radius in the viewer (1% and 100 times).
const query = "embed=1&model=/forest.glb&preset=fidelity&env=none&tonemap=none&exposure=1&msaa=4&dpr=1&dynres=0&wind=0&radius=60&elev=20&azim=40&fov=50";
// Shader lines replaced in the page only, to split the cost of the opaque pass. "static" skips deform and must keep the
// image (the forest has no morphs, skin or wind). The other two change it on purpose: "flat" returns one colour from the
// pixel shader, "clipped" moves every triangle out of view, which leaves the vertex work alone.
const still = ["let d = deform(v, o);",
  "let d = array<vec4f, 3>(o.model * vec4f(v.position, 1.0), vec4f(v.normal, 0.0), vec4f(v.tangent.xyz, 0.0));"];
const flat = ["let uvNormal = slotUv(2u, in.uv);", "if (g.params.z > -1.0) { return vec4f(0.2, 0.4, 0.2, 1.0); }\n let uvNormal = slotUv(2u, in.uv);"];
const clipped = ["out.clip = g.viewProj * d[0];", "out.clip = vec4f(d[0].xy * 1e-9 + 5.0, 0.5, 1.0);"];
// "bare" returns the colour of "flat" from an entry point that reads no vertex output and never discards.
const bare = ["@fragment fn fs(in: VOut, @builtin(front_facing) front: bool) -> @location(0) vec4f {",
  "@fragment fn fs() -> @location(0) vec4f { return vec4f(0.2, 0.4, 0.2, 1.0); }\n fn fsUnused(in: VOut, front: bool) -> vec4f {"];
// "reading" is "bare" plus a read of every vertex output: bare against it is the price of the outputs, it against flat the
// price of the pixel shader's unused body. "plainoutput" copies the scene in the output pass and skips the rest of it.
// Settled on SwiftShader (855491f): discard and the barycentric corner cost nothing measurable.
const reading = [bare[0], bare[0] + ` let all = vec4f(in.world, in.scale) + vec4f(in.normal, 0.0) + in.uv + in.color + in.tangent + vec4f(in.bary, 0.0);
  return vec4f(0.2, 0.4, 0.2, 1.0) + all * 1e-9; }\n fn fsUnused(in: VOut, front: bool) -> vec4f {`];
const copied = "let texel = textureLoad(hdr, vec2i(in.pos.xy), 0);";
const plainoutput = [copied, copied + " if (g.params.z > -1.0) { return vec4f(texel.rgb, 1.0); }"];
const entries = [
  { name: "sufficit", variant: "automatic", url: `/?${query}` },
  // Diagnostics, not contenders: the same page with less work (see patches), to tell vertices from pixels.
  { name: "sufficit", variant: "static", url: `/?${query}`, patches: [still] },
  { name: "sufficit", variant: "flat", url: `/?${query}`, patches: [flat] },
  { name: "sufficit", variant: "bare", url: `/?${query}`, patches: [bare] },
  { name: "sufficit", variant: "reading", url: `/?${query}`, patches: [reading] },
  { name: "sufficit", variant: "plainoutput", url: `/?${query}`, patches: [plainoutput] },
  { name: "sufficit", variant: "clipped", url: `/?${query}`, patches: [clipped] },
  { name: "three", variant: "nodes", url: "/compare/three.html" },
  { name: "three", variant: "instanced", url: "/compare/three.html?instanced=1" },
  { name: "babylon", variant: "nodes", url: "/compare/babylon.html" },
  { name: "babylon", variant: "instanced", url: "/compare/babylon.html?instanced=1" }];

const flags = gpu === "swiftshader"
  ? ["--enable-unsafe-webgpu", "--enable-features=Vulkan", "--use-vulkan=swiftshader", "--use-webgpu-adapter=swiftshader",
    "--use-angle=swiftshader", "--enable-unsafe-swiftshader"]
  : ["--enable-unsafe-webgpu", "--ignore-gpu-blocklist"];
const browser = await chromium.launch({ executablePath: process.env.CHROME ?? "/usr/bin/google-chrome", headless: gpu !== "real", args: flags });
const at = (values, share) => values.length ? [...values].sort((a, b) => a - b)[Math.min(values.length - 1, Math.floor(values.length * share))] : null;
const results = [];
let failed = false;

for (let run = 0; run < runs; run++) {
  // Another engine goes first in each run, so that heat and clocks do not always favour the same one.
  for (const entry of entries.map((_, i) => entries[(i + run) % entries.length])) {
    const page = await browser.newPage({ viewport: { width: 1280, height: 720 }, deviceScaleFactor: 1 });
    const errors = [];
    page.on("pageerror", (e) => errors.push(String(e)));
    page.on("console", (m) => { if (m.type() === "error" && !m.text().includes("404")) errors.push(m.text()); });
    const own = entry.name === "sufficit";
    try {
      if (entry.patches) await page.addInitScript((patches) => {
        const create = GPUDevice.prototype.createShaderModule;
        globalThis.patched = patches.map(() => 0);
        GPUDevice.prototype.createShaderModule = function (descriptor) {
          let code = descriptor.code;
          patches.forEach(([from, to], i) => { if (code.includes(from)) { globalThis.patched[i]++; code = code.replaceAll(from, to); } });
          return create.call(this, { ...descriptor, code });
        };
      }, entry.patches);
      await page.goto(base + entry.url);
      await page.waitForFunction((viewer) => viewer
        ? /fps/.test(document.querySelector(".status")?.textContent ?? "") : globalThis.comparison?.ready, own, { timeout: 240000 });
      if (entry.patches && !(await page.evaluate(() => globalThis.patched.every((n) => n > 0)))) throw new Error("a shader patch did not apply");
      await page.waitForTimeout(7000);
      const adapter = await page.evaluate(async () => {
        const info = (await navigator.gpu?.requestAdapter())?.info;
        return info ? [info.vendor, info.architecture, info.description].filter(Boolean).join(" ") : null;
      });
      // One observer for every engine: the intervals between animation frames.
      const sample = await page.evaluate((count) => new Promise((done) => {
        const s = globalThis.comparison, intervals = [], status = [];
        if (s) s.cpu.length = s.gpu.length = 0;
        let last = 0;
        const step = (now) => {
          if (last) intervals.push(now - last);
          last = now;
          const line = document.querySelector(".status")?.textContent;
          if (line && status.at(-1) !== line) status.push(line);
          if (intervals.length < count) requestAnimationFrame(step);
          else done({ intervals, status, cpu: s?.cpu ?? [], gpu: s?.gpu ?? [], draws: s?.draws ?? null });
        };
        requestAnimationFrame(step);
      }), frames);
      if (own) {
        // The viewer reports averages twice a second: C# plus the JavaScript that encodes the frame.
        const read = (line, pattern) => Number(line.match(pattern)?.[1] ?? NaN);
        sample.cpu = sample.status.map((l) => read(l, /C# ([\d.]+) ms/) + read(l, /JS ([\d.]+) ms/)).filter(Number.isFinite);
        sample.gpu = sample.status.map((l) => read(l, /GPU ([\d.]+) ms/)).filter(Number.isFinite);
        sample.draws = read(sample.status.at(-1) ?? "", /(\d+) draws/);
        // The latest GPU time of each pass, to see where a difference comes from.
        sample.passes = sample.status.at(-1)?.match(/GPU [\d.]+ ms \((.*?)\)(?: ·|\s*$)/)?.[1] ?? null;
      }
      if (run === 0) await page.screenshot({ path: join(output, `${entry.name}-${entry.variant}.png`), timeout: 180000 });
      results.push({ run, name: entry.name, variant: entry.variant, adapter, draws: sample.draws, p50: at(sample.intervals, .5),
        p95: at(sample.intervals, .95), cpu: at(sample.cpu, .5), gpu: at(sample.gpu, .5), passes: sample.passes, status: own ? sample.status.at(-1) : undefined, errors });
    } catch (e) { errors.push(String(e)); results.push({ run, name: entry.name, variant: entry.variant, errors }); }
    if (errors.length) { failed = true; console.error(`${entry.name} ${entry.variant}: ${errors.slice(0, 3).join("; ")}`); }
    await page.close();
  }
}
const version = browser.version();
await browser.close();
server.close();
await writeFile(join(output, "results.json"), JSON.stringify({ browser: version, gpu, frames, results }, null, 2));

const cell = (rows, key) => {
  const values = rows.map((r) => r[key]).filter((v) => Number.isFinite(v));
  return values.length ? `${at(values, .5).toFixed(2)} (${Math.min(...values).toFixed(2)}-${Math.max(...values).toFixed(2)})` : "n/a";
};
console.log(`Chrome ${version}, ${gpu}, ${results.find((r) => r.adapter)?.adapter ?? "no adapter"}; median (lowest-highest) of ${runs} runs, ms`);
console.log("| Engine | Variant | Draws | p50 interval | p95 interval | CPU | GPU |\n|---|---|---|---|---|---|---|");
for (const { name, variant } of entries) {
  const rows = results.filter((r) => r.name === name && r.variant === variant);
  console.log(`| ${name} | ${variant} | ${rows.find((r) => r.draws)?.draws ?? "n/a"} | ${["p50", "p95", "cpu", "gpu"].map((k) => cell(rows, k)).join(" | ")} |`);
}
process.exit(failed ? 1 : 0);
