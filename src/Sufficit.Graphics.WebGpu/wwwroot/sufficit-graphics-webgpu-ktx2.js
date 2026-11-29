// Purpose: KTX2 / Basis Universal textures for the Sufficit.Graphics WebGPU executor. Transcodes in a small pool of
//          workers (sufficit-graphics-webgpu-ktx2-worker.js), so large textures do not freeze the page, to the first
//          GPU-compressed format of the C# table that the device supports, or to RGBA8; then uploads every mip level.
//          The Basis transcoder (wwwroot/basis, fetched at build time from the pinned upstream release) is downloaded only
//          when the first KTX2 texture appears. Without workers it transcodes on the main thread.
// Usage: imported lazily by sufficit-graphics-webgpu.js (createTexture with mime "image/ktx2").
// Last modified: 2026-11-29

const urls = {
  script: new URL("./basis/basis_transcoder.js", import.meta.url).href,
  wasm: new URL("./basis/basis_transcoder.wasm", import.meta.url).href,
  worker: new URL("./sufficit-graphics-webgpu-ktx2-worker.js", import.meta.url).href,
};
const pool = [];
const pending = new Map();
let nextId = 0, nextWorker = 0, workersFailed = false, mainThread = null;

function loadScript(src) {
  return new Promise((ok, fail) => {
    const element = document.createElement("script");
    element.src = src;
    element.onload = ok;
    element.onerror = () => fail(new Error(`Script not found (${src}).`));
    document.head.appendChild(element);
  });
}

// Up to four workers, leaving a core for the page. Each one loads the transcoder once, on its first texture.
function worker() {
  if (workersFailed || typeof Worker === "undefined") return null;
  try {
    if (pool.length < Math.min(4, Math.max(1, (navigator.hardwareConcurrency ?? 2) - 1))) {
      const w = new Worker(urls.worker);
      w.onmessage = (event) => {
        const job = pending.get(event.data.id);
        if (!job) return;
        pending.delete(event.data.id);
        if (event.data.error) job.fail(new Error(event.data.error)); else job.done(event.data);
      };
      // A worker that cannot start (a content security policy, for example) sends its jobs to the main thread.
      w.onerror = (event) => {
        event.preventDefault?.();
        workersFailed = true;
        for (const [id, job] of pending) if (job.worker === w) { pending.delete(id); job.retry(); }
      };
      pool.push(w);
    }
    return pool[nextWorker++ % pool.length];
  } catch { workersFailed = true; return null; }
}

function onMainThread(bytes, targets) {
  mainThread ??= (async () => {
    await loadScript(urls.worker);
    if (!globalThis.BASIS) await loadScript(urls.script);
    const { start } = globalThis.SufficitGraphicsKtx2;
    return start(globalThis.BASIS, urls.wasm);
  })();
  mainThread.catch(() => { mainThread = null; });
  return mainThread.then((module) => globalThis.SufficitGraphicsKtx2.transcode(module, bytes, targets));
}

function transcode(data, targets) {
  const run = () => {
    const w = worker();
    if (!w) return onMainThread(new Uint8Array(data.buffer, data.byteOffset, data.byteLength), targets);
    return new Promise((done, fail) => {
      const id = nextId++;
      pending.set(id, { worker: w, done, fail, retry: () => run().then(done, fail) });
      // A private copy goes to the worker; the caller keeps its bytes.
      const copy = data.slice().buffer;
      w.postMessage({ id, urls, data: copy, targets }, [copy]);
    });
  };
  return run();
}

// Transcodes every mip level of a KTX2 file and returns the GPU texture. `formats` comes from C#, in order of preference:
// { feature, basis, format, blockBytes }.
export async function createKtx2Texture(executor, data, srgb, formats) {
  const device = executor.device;
  const supported = formats.filter((f) => device.features.has(f.feature));
  const { width, height, levels, target, images } = await transcode(data, supported.map((f) => ({ basis: f.basis, blockBytes: f.blockBytes })));
  const chosen = target >= 0 ? supported[target] : null;
  const name = (chosen ? chosen.format : "rgba8unorm") + (srgb ? "-srgb" : "");
  // Uncompressed with a single level: build the mip chain on the GPU like any other image.
  const generate = !chosen && levels === 1;
  const count = generate ? Math.floor(Math.log2(Math.max(width, height))) + 1 : levels;
  const texture = device.createTexture({ size: [width, height], format: name, mipLevelCount: count,
    usage: GPUTextureUsage.TEXTURE_BINDING | GPUTextureUsage.COPY_DST | (generate ? GPUTextureUsage.RENDER_ATTACHMENT : 0) });
  for (let level = 0; level < levels; level++) {
    const w = Math.max(1, width >> level), h = Math.max(1, height >> level);
    // Compressed levels are copied in whole blocks: the physical size rounds up to the block size.
    const layout = chosen ? { bytesPerRow: Math.ceil(w / 4) * chosen.blockBytes, rowsPerImage: Math.ceil(h / 4) } : { bytesPerRow: w * 4, rowsPerImage: h };
    const size = chosen ? [Math.ceil(w / 4) * 4, Math.ceil(h / 4) * 4] : [w, h];
    device.queue.writeTexture({ texture, mipLevel: level }, images[level], layout, size);
  }
  if (generate) executor.mipmaps(texture, name, count);
  return texture;
}
