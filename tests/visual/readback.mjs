// Purpose: headless test of pixel readback (C34) through the published viewer's readback probe (readback=1): the
//          main-thread executor's ReadPixelsAsync must equal a page screenshot of the canvas, a region its crop, the linear
//          scene must be finite half floats at the render size; a renderer created through the worker host's JSImport
//          channel on an OffscreenCanvas must draw the same image and post it with PostPixelsAsync; raw textures edited
//          in place must change colour on both channels. Then the same probe in the viewer's rendering worker (worker=1, a
//          real dedicated Worker running .NET without Blazor on a transferred OffscreenCanvas): output, region and linear
//          scene posted to the page with PostPixelsAsync against the page screenshot and the main thread, a raw texture
//          edited in place, and the bytes steady frames allocate in the worker's runtime.
// Usage: node readback.mjs <publish/wwwroot> [--query <viewer query>]   (CHROME=<path> overrides /usr/bin/google-chrome;
//        set TMPDIR to keep the browser profile out of /tmp)
// Last modified: 2026-12-02 (the probe in a real worker, worker=1)
import { createServer } from "node:http";
import { readFile, writeFile, mkdir } from "node:fs/promises";
import { existsSync, readdirSync, statSync } from "node:fs";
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
// One viewer page with the probe: its canvas screenshot, the probe's report and the readbacks it published.
async function probe(worker) {
  const page = await browser.newPage({ viewport: { width: 640, height: 520 } });
  page.on("pageerror", (e) => errors.push(`${worker ? "worker page: " : ""}${e}`));
  page.on("console", (m) => {
    const text = m.text();
    if ((m.type() === "error" && !text.includes("404")) || /WebGPU validation error|Destroyed texture|Destroyed buffer/.test(text)) errors.push(`${worker ? "worker page: " : ""}${text}`);
  });
  await page.goto(`http://127.0.0.1:${server.address().port}/?${query}&still=1&readback=1${worker ? "&worker=1" : ""}`);
  await page.waitForFunction(() => /fps/.test(document.querySelector(".status")?.textContent ?? ""), null, { timeout: 240000 });
  await page.waitForTimeout(4000);
  const box = await page.locator("canvas").boundingBox();
  const [left, top] = [Math.floor(box.x), Math.floor(box.y)];
  const clip = { x: left, y: top, width: Math.ceil(box.x + box.width) - left, height: Math.ceil(box.y + box.height) - top };
  const shot = PNG.sync.read(await page.screenshot({ clip, timeout: 180000 }));
  await page.evaluate(() => { globalThis.__sgProbeGo = true; });
  // Software WebGPU on CI runners draws this scene at about one frame a second; the probe waits for frames.
  await page.waitForFunction(() => globalThis.__sgReadback?.done, null, { timeout: 900000 });
  const done = await page.evaluate(() => globalThis.__sgReadback.done);
  const get = (key) => page.evaluate((key) => {
    const r = globalThis.__sgReadback[key];
    if (!r) return null;
    let s = "";
    for (let i = 0; i < r.data.length; i += 0x8000) s += String.fromCharCode(...r.data.subarray(i, i + 0x8000));
    return { width: r.width, height: r.height, format: r.format, tag: r.tag, data: btoa(s) };
  }, key).then((r) => r && { ...r, data: Buffer.from(r.data, "base64") });
  const keys = worker ? ["main", "region", "linear"] : ["main", "region", "linear", "host", "posted"];
  const results = Object.fromEntries(await Promise.all(keys.map(async (key) => [key, await get(key)])));
  await page.close();
  return { shot, done, ...results };
}
const errors = [];
const { shot, done, main, region, linear, host, posted } = await probe(false);
// The same scene in the viewer's rendering worker (worker=1): a dedicated Worker running the .NET runtime without Blazor on
// a transferred OffscreenCanvas, its pixels posted to the page with PostPixelsAsync.
const inWorker = await probe(true);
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
// Output against the page screenshot, a region against its crop, the linear scene finite half floats at the output size.
async function readbacks(label, { shot, done, main, region, linear }) {
  if (done.error) check(`${label}probe`, false, done.error.split("\n")[0]);
  if (main) {
    await mkdir(out, { recursive: true });
    const png = new PNG({ width: main.width, height: main.height });
    main.data.copy(png.data);
    await writeFile(join(out, `readback-${label ? "worker" : "main"}.png`), PNG.sync.write(png));
    const sameSize = main.width === shot.width && main.height === shot.height;
    check(`${label}output = screenshot`, sameSize && meanDiff(main.data, shot.data) <= 1, sameSize ? `${main.width}x${main.height}, mean ${meanDiff(main.data, shot.data).toFixed(3)}` : `sizes ${main.width}x${main.height} and ${shot.width}x${shot.height}`);
  } else check(`${label}output`, false, "missing");
  if (main && region) {
    const [x0, y0] = [Math.floor(main.width / 4), Math.floor(main.height / 4)];
    let same = region.width === Math.floor(main.width / 2) && region.height === Math.floor(main.height / 2);
    for (let y = 0; same && y < region.height; y++)
      same = main.data.subarray(((y + y0) * main.width + x0) * 4, ((y + y0) * main.width + x0 + region.width) * 4).equals(region.data.subarray(y * region.width * 4, (y + 1) * region.width * 4));
    check(`${label}region = crop`, same, `${region.width}x${region.height}`);
  } else check(`${label}region`, false, "missing");
  if (linear) {
    const values = new Uint16Array(linear.data.buffer, linear.data.byteOffset, linear.data.length / 2);
    let finite = true, sum = 0;
    for (let i = 0; i < values.length; i++) { const v = half(values[i]); if (!Number.isFinite(v)) finite = false; if (i % 4 < 3) sum += v; }
    check(`${label}linear scene`, linear.format === "rgba16float" && finite && linear.width === main?.width, `${linear.width}x${linear.height} ${linear.format}, mean ${(sum / (values.length * .75)).toFixed(4)}`);
  } else check(`${label}linear`, false, "missing");
}
await readbacks("", { shot, done, main, region, linear });
if (main && host) {
  const sameSize = host.width === main.width && host.height === main.height;
  check("worker host channel = main thread", sameSize && meanDiff(host.data, main.data) <= 2.5, sameSize ? `mean ${meanDiff(host.data, main.data).toFixed(3)}` : `${host.width}x${host.height}`);
} else check("host", false, "missing");
if (host && posted) check("PostPixelsAsync", posted.tag === "probe" && posted.format === "rgba8" && posted.width === host.width && meanDiff(posted.data, host.data) <= .5,
  `${posted.width}x${posted.height} ${posted.format}, mean ${meanDiff(posted.data, host.data).toFixed(3)}`);
else check("PostPixelsAsync", false, "missing");
await readbacks("worker: ", inWorker);
if (main && inWorker.main) {
  const sameSize = inWorker.main.width === main.width && inWorker.main.height === main.height;
  check("worker: output = main thread", sameSize && meanDiff(inWorker.main.data, main.data) <= 1, sameSize ? `mean ${meanDiff(inWorker.main.data, main.data).toFixed(3)}` : `${inWorker.main.width}x${inWorker.main.height}`);
}
const raw = { mainRaw: done.mainRaw, hostRaw: done.hostRaw, "worker: workerRaw": inWorker.done.workerRaw };
for (const [key, value] of Object.entries(raw)) {
  const [before, after, detached, reattached] = (value ?? "").split(";").map((t) => t.split(",").map(Number));
  check(`${key} texture updated in place`, !!before && before[0] > 2 * before[1] && after[1] > 2 * after[0], value ?? "missing");
  check(key + " texture detached and reattached", !!detached && !!reattached && detached[0] > .25
    && Math.max(...detached) - Math.min(...detached) < .02
    && reattached.every((channel, index) => Math.abs(channel - after[index]) < .02), value ?? "missing");
}
// Steady frames with the status line held allocate nothing in either runtime: the frame path (FrameExports, on the page and
// through the worker host) and the viewer's frame callback. Each probe reads the bytes over 3 and over 11 frames (each window
// holds one wait); the difference is per frame. Checked on AOT builds (the published viewer, whose dotnet.native.wasm holds
// the compiled assemblies); the IL interpreter allocates on its own (about 64 bytes for a call that allocates nothing AOT),
// so an interpreted build only reports the numbers.
const aot = readdirSync(join(root, "_framework")).some((f) => /^dotnet\.native\..*wasm$/.test(f) && statSync(join(root, "_framework", f)).size > 5e6);
for (const [label, report] of [["main thread", done], ["worker", inWorker.done]]) {
  const perFrame = Number(report.alloc?.match(/: (-?[\d.]+) bytes per frame/)?.[1] ?? NaN);
  if (aot) check(`${label}: allocations per steady frame`, Math.abs(perFrame) <= 16, report.alloc ?? "missing");
  else rows.push(`INFO ${label}: allocations per steady frame (interpreted build, not checked): ${report.alloc ?? "missing"}`);
}
check("page errors", errors.length === 0, errors.slice(0, 3).join(" | ") || "none");
console.log(rows.join("\n"));
process.exit(failures ? 1 : 0);
