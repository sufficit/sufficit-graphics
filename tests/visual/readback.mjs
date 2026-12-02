// Purpose: headless test of pixel readback (C34) through the published viewer's readback probe (readback=1): the
//          main-thread executor's ReadPixelsAsync must equal a page screenshot of the canvas, a region its crop, the linear
//          scene must be finite half floats at the render size; a renderer created through the worker host's JSImport
//          channel on an OffscreenCanvas must draw the same image and post it with PostPixelsAsync; raw textures edited
//          in place must change colour on both channels.
// Usage: node readback.mjs <publish/wwwroot> [--query <viewer query>]   (CHROME=<path> overrides /usr/bin/google-chrome;
//        set TMPDIR to keep the browser profile out of /tmp)
// Last modified: 2026-12-02
import { createServer } from "node:http";
import { readFile, writeFile, mkdir } from "node:fs/promises";
import { existsSync } from "node:fs";
import { extname, join, resolve, dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { chromium } from "playwright-core";
import { PNG } from "pngjs";

const here = dirname(fileURLToPath(import.meta.url));
const args = process.argv.slice(2);
const root = resolve(args[0] ?? "publish/wwwroot");
const query = args.includes("--query") ? args[args.indexOf("--query") + 1] : "demo=glass&radius=6&fov=45&elev=35&azim=20&ty=0.4";
const out = join(here, "output");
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

const browser = await chromium.launch({ executablePath: process.env.CHROME ?? "/usr/bin/google-chrome", args: [
  "--enable-unsafe-webgpu", "--enable-features=Vulkan", "--use-vulkan=swiftshader", "--use-webgpu-adapter=swiftshader",
  "--use-angle=swiftshader", "--enable-unsafe-swiftshader"] });
const page = await browser.newPage({ viewport: { width: 640, height: 520 } });
const errors = [];
page.on("pageerror", (e) => errors.push(String(e)));
page.on("console", (m) => {
  const text = m.text();
  if ((m.type() === "error" && !text.includes("404")) || /WebGPU validation error|Destroyed texture|Destroyed buffer/.test(text)) errors.push(text);
});
await page.goto(`http://127.0.0.1:${server.address().port}/?${query}&still=1&readback=1`);
await page.waitForFunction(() => /fps/.test(document.querySelector(".status")?.textContent ?? ""), null, { timeout: 240000 });
await page.waitForTimeout(4000);
const box = await page.locator("canvas").boundingBox();
const [left, top] = [Math.floor(box.x), Math.floor(box.y)];
const clip = { x: left, y: top, width: Math.ceil(box.x + box.width) - left, height: Math.ceil(box.y + box.height) - top };
const shot = PNG.sync.read(await page.screenshot({ clip, timeout: 180000 }));
await page.evaluate(() => { globalThis.__sgProbeGo = true; });
await page.waitForFunction(() => globalThis.__sgReadback?.done, null, { timeout: 240000 });
const done = await page.evaluate(() => globalThis.__sgReadback.done);
const get = (key) => page.evaluate((key) => {
  const r = key === "posted" ? globalThis.__sgReadback.posted : globalThis.__sgReadback[key];
  if (!r) return null;
  let s = "";
  for (let i = 0; i < r.data.length; i += 0x8000) s += String.fromCharCode(...r.data.subarray(i, i + 0x8000));
  return { width: r.width, height: r.height, format: r.format, tag: r.tag, data: btoa(s) };
}, key).then((r) => r && { ...r, data: Buffer.from(r.data, "base64") });
const [main, region, linear, host, posted] = await Promise.all(["main", "region", "linear", "host", "posted"].map(get));
await browser.close();
server.close();

const rows = [];
let failures = 0;
const check = (name, pass, detail) => { rows.push(`${pass ? "PASS" : "FAIL"} ${name}: ${detail}`); if (!pass) failures++; };
// Mean absolute difference per channel (0..255) over RGB, as tests/visual/run.mjs measures.
const meanDiff = (a, b) => {
  let total = 0;
  for (let i = 0; i < a.length; i += 4) total += (Math.abs(a[i] - b[i]) + Math.abs(a[i + 1] - b[i + 1]) + Math.abs(a[i + 2] - b[i + 2])) / 3;
  return total / (a.length / 4);
};
const half = (h) => {
  const s = h >> 15 ? -1 : 1, e = (h >> 10) & 31, f = h & 1023;
  return e === 0 ? s * 2 ** -14 * (f / 1024) : e === 31 ? (f ? NaN : s * Infinity) : s * 2 ** (e - 15) * (1 + f / 1024);
};
if (done.error) check("probe", false, done.error.split("\n")[0]);
if (main) {
  await mkdir(out, { recursive: true });
  const png = new PNG({ width: main.width, height: main.height });
  main.data.copy(png.data);
  await writeFile(join(out, "readback-main.png"), PNG.sync.write(png));
  const sameSize = main.width === shot.width && main.height === shot.height;
  check("output = screenshot", sameSize && meanDiff(main.data, shot.data) <= 1, sameSize ? `${main.width}x${main.height}, mean ${meanDiff(main.data, shot.data).toFixed(3)}` : `sizes ${main.width}x${main.height} and ${shot.width}x${shot.height}`);
}
if (main && region) {
  const [x0, y0] = [Math.floor(main.width / 4), Math.floor(main.height / 4)];
  let same = region.width === Math.floor(main.width / 2) && region.height === Math.floor(main.height / 2);
  for (let y = 0; same && y < region.height; y++)
    same = main.data.subarray(((y + y0) * main.width + x0) * 4, ((y + y0) * main.width + x0 + region.width) * 4).equals(region.data.subarray(y * region.width * 4, (y + 1) * region.width * 4));
  check("region = crop", same, `${region.width}x${region.height}`);
} else check("region", false, "missing");
if (linear) {
  const values = new Uint16Array(linear.data.buffer, linear.data.byteOffset, linear.data.length / 2);
  let finite = true, sum = 0;
  for (let i = 0; i < values.length; i++) { const v = half(values[i]); if (!Number.isFinite(v)) finite = false; if (i % 4 < 3) sum += v; }
  check("linear scene", linear.format === "rgba16float" && finite && linear.width === main?.width, `${linear.width}x${linear.height} ${linear.format}, mean ${(sum / (values.length * .75)).toFixed(4)}`);
} else check("linear", false, "missing");
if (main && host) {
  const sameSize = host.width === main.width && host.height === main.height;
  check("worker host channel = main thread", sameSize && meanDiff(host.data, main.data) <= 2.5, sameSize ? `mean ${meanDiff(host.data, main.data).toFixed(3)}` : `${host.width}x${host.height}`);
} else check("host", false, "missing");
if (host && posted) check("PostPixelsAsync", posted.tag === "probe" && posted.format === "rgba8" && posted.width === host.width && meanDiff(posted.data, host.data) <= .5,
  `${posted.width}x${posted.height} ${posted.format}, mean ${meanDiff(posted.data, host.data).toFixed(3)}`);
else check("PostPixelsAsync", false, "missing");
for (const key of ["mainRaw", "hostRaw"]) {
  const [before, after] = (done[key] ?? "").split(";").map((t) => t.split(",").map(Number));
  check(`${key} texture updated in place`, !!before && before[0] > 2 * before[1] && after[1] > 2 * after[0], done[key] ?? "missing");
}
check("page errors", errors.length === 0, errors.slice(0, 3).join(" | ") || "none");
console.log(rows.join("\n"));
process.exit(failures ? 1 : 0);
