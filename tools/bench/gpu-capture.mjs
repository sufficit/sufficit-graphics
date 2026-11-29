// Purpose: capture frames of the published Sufficit.Graphics viewer straight from the GPU. It copies the canvas texture
//          to a buffer right after the frame is submitted, so it works where the headless compositor shows a black
//          canvas (NVIDIA without a DRM render node, for example) and proves what the adapter really drew.
// Usage: node tools/bench/gpu-capture.mjs <publish/wwwroot> <output dir> [--gpu real|swiftshader]
//        (CHROME=<path> overrides /usr/bin/google-chrome; needs `npm ci --prefix tests/visual`; the scenarios are those
//        of tests/visual/scenarios.json, so the PNG files compare directly with tests/visual/goldens)
// Last modified: 2026-11-29
import { createServer } from "node:http";
import { readFile, writeFile, mkdir } from "node:fs/promises";
import { existsSync, readFileSync } from "node:fs";
import { extname, join, resolve, dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { createRequire } from "node:module";

const here = dirname(fileURLToPath(import.meta.url));
const require = createRequire(join(here, "../../tests/visual/package.json"));
const { chromium } = require("playwright-core");
const { PNG } = require("pngjs");
const args = process.argv.slice(2);
const root = resolve(args[0] ?? "publish/wwwroot");
const out = resolve(args[1] ?? "capture");
const gpu = args.includes("--gpu") ? args[args.indexOf("--gpu") + 1] : "real";
const scenarios = JSON.parse(readFileSync(join(here, "../../tests/visual/scenarios.json"), "utf8"));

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

const flags = gpu === "swiftshader"
  ? ["--enable-unsafe-webgpu", "--enable-features=Vulkan", "--use-vulkan=swiftshader", "--use-webgpu-adapter=swiftshader", "--use-angle=swiftshader", "--enable-unsafe-swiftshader"]
  : ["--enable-unsafe-webgpu", "--enable-features=Vulkan", "--use-vulkan=native", "--use-angle=vulkan", "--disable-vulkan-surface", "--ignore-gpu-blocklist"];
const browser = await chromium.launch({ executablePath: process.env.CHROME ?? "/usr/bin/google-chrome", args: flags });
await mkdir(out, { recursive: true });

// Runs in the page before the viewer: lets the canvas texture be copied, remembers it, and copies it once on request.
function instrument() {
  const configure = GPUCanvasContext.prototype.configure, current = GPUCanvasContext.prototype.getCurrentTexture, submit = GPUQueue.prototype.submit;
  let device = null, last = null, format = null;
  GPUCanvasContext.prototype.configure = function (d) {
    device = d.device; format = d.format;
    return configure.call(this, { ...d, usage: (d.usage ?? GPUTextureUsage.RENDER_ATTACHMENT) | GPUTextureUsage.COPY_SRC });
  };
  GPUCanvasContext.prototype.getCurrentTexture = function () { last = current.call(this); return last; };
  GPUQueue.prototype.submit = function (buffers) {
    const result = submit.call(this, buffers);
    if (!globalThis.__capture || !last || !device) return result;
    globalThis.__capture = false;
    // The texture stays valid until the end of this task: copy it now, in whole 256-byte rows.
    const width = last.width, height = last.height, row = Math.ceil(width * 4 / 256) * 256;
    const buffer = device.createBuffer({ size: row * height, usage: GPUBufferUsage.COPY_DST | GPUBufferUsage.MAP_READ });
    const encoder = device.createCommandEncoder();
    encoder.copyTextureToBuffer({ texture: last }, { buffer, bytesPerRow: row }, [width, height]);
    submit.call(this, [encoder.finish()]);
    buffer.mapAsync(GPUMapMode.READ).then(() => {
      const bytes = new Uint8Array(buffer.getMappedRange());
      let text = "";
      for (let i = 0; i < bytes.length; i += 32768) text += String.fromCharCode.apply(null, bytes.subarray(i, i + 32768));
      globalThis.__captured = { width, height, row, format, data: btoa(text) };
    });
    return result;
  };
}

let failed = false;
for (const scenario of scenarios) {
  if (scenario.model && !existsSync(join(root, "models", `${scenario.model}.glb`))) { console.log(`${scenario.name}: skipped, models/${scenario.model}.glb is missing`); continue; }
  const page = await browser.newPage({ viewport: { width: 640, height: 520 } });
  const errors = [];
  page.on("pageerror", (e) => errors.push(String(e)));
  page.on("console", (m) => { if (m.type() === "error" && !m.text().includes("404")) errors.push(m.text().slice(0, 200)); });
  await page.addInitScript(instrument);
  await page.goto(`http://127.0.0.1:${server.address().port}/?${scenario.query}`);
  await page.waitForFunction(() => /fps/.test(document.querySelector(".status")?.textContent ?? ""), null, { timeout: 240000 });
  await page.waitForTimeout(5000);
  const adapter = ((await page.textContent(".status")) ?? "").match(/WebGPU \(([^)]*)\)/)?.[1] ?? "no WebGPU adapter";
  await page.evaluate(() => { globalThis.__capture = true; });
  await page.waitForFunction(() => !!globalThis.__captured, null, { timeout: 30000 });
  const frame = await page.evaluate(() => globalThis.__captured);
  await page.close();
  const raw = Buffer.from(frame.data, "base64"), png = new PNG({ width: frame.width, height: frame.height });
  const [r, b] = frame.format.startsWith("bgra") ? [2, 0] : [0, 2];
  let sum = 0;
  for (let y = 0; y < frame.height; y++)
    for (let x = 0; x < frame.width; x++) {
      const s = y * frame.row + x * 4, d = (y * frame.width + x) * 4;
      png.data[d] = raw[s + r]; png.data[d + 1] = raw[s + 1]; png.data[d + 2] = raw[s + b]; png.data[d + 3] = 255;
      sum += png.data[d] + png.data[d + 1] + png.data[d + 2];
    }
  await writeFile(join(out, `${scenario.name}.png`), PNG.sync.write(png));
  // Against the golden of the same scenario, over the rows both images have (a page clip can be one row taller).
  let against = "";
  const golden = join(here, "../../tests/visual/goldens", `${scenario.name}.png`);
  if (existsSync(golden)) {
    const g = PNG.sync.read(readFileSync(golden));
    if (g.width === frame.width) {
      const rows = Math.min(g.height, frame.height);
      let total = 0, off = 0;
      for (let i = 0; i < rows * frame.width * 4; i += 4) {
        const d = (Math.abs(png.data[i] - g.data[i]) + Math.abs(png.data[i + 1] - g.data[i + 1]) + Math.abs(png.data[i + 2] - g.data[i + 2])) / 3;
        total += d; if (d > 24) off++;
      }
      against = `, against the golden: mean ${(total / (rows * frame.width)).toFixed(2)}, off ${(100 * off / (rows * frame.width)).toFixed(2)}%`;
    }
  }
  if (errors.length) failed = true;
  console.log(`${scenario.name}: ${adapter}, ${frame.width}x${frame.height} ${frame.format}, mean level ${(sum / (frame.width * frame.height * 3)).toFixed(1)}${against}` +
    (errors.length ? `, errors: ${errors.slice(0, 2).join("; ")}` : ""));
}
await browser.close();
server.close();
process.exit(failed ? 1 : 0);
