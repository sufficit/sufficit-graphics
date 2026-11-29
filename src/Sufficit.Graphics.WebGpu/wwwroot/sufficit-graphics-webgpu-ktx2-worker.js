// Purpose: transcode KTX2 / Basis Universal textures off the main thread for the Sufficit.Graphics WebGPU executor. As a
//          worker it answers { id, urls, data, targets } with the transcoded mip levels; loaded as a plain script on the
//          main thread (fallback when workers are unavailable) it only defines globalThis.SufficitGraphicsKtx2.
// Usage: started by sufficit-graphics-webgpu-ktx2.js; not for direct use.
// Last modified: 2026-11-29
(() => {
  const RGBA32 = 13; // basist::transcoder_texture_format::cTFRGBA32

  // Every mip level of one KTX2 file. `targets` are the compressed formats the device supports, in order of preference
  // ({ basis, blockBytes }); block formats need a base size in whole 4x4 blocks, anything else becomes RGBA8.
  function transcode(module, bytes, targets) {
    const file = new module.KTX2File(bytes);
    try {
      if (!file.isValid()) throw new Error("not a valid KTX2 file");
      const width = file.getWidth(), height = file.getHeight(), levels = Math.max(1, file.getLevels());
      if (!file.startTranscoding()) throw new Error("the Basis transcoder could not start");
      const target = width % 4 === 0 && height % 4 === 0 && targets.length > 0 ? 0 : -1;
      const basis = target >= 0 ? targets[target].basis : RGBA32;
      const images = [];
      for (let level = 0; level < levels; level++) {
        const pixels = new Uint8Array(file.getImageTranscodedSizeInBytes(level, 0, 0, basis));
        if (!file.transcodeImage(pixels, level, 0, 0, basis, 0, -1, -1)) throw new Error(`level ${level} could not be transcoded`);
        images.push(pixels);
      }
      return { width, height, levels, target, images };
    } finally { file.close(); file.delete(); }
  }

  async function start(BASIS, wasmUrl) {
    const response = await fetch(wasmUrl);
    if (!response.ok) throw new Error(`Basis transcoder not found (${response.status} ${wasmUrl}).`);
    const module = await BASIS({ wasmBinary: await response.arrayBuffer() });
    module.initializeBasis();
    return module;
  }

  if (typeof WorkerGlobalScope !== "undefined" && self instanceof WorkerGlobalScope) {
    let module = null;
    self.onmessage = async (event) => {
      const { id, urls, data, targets } = event.data;
      try {
        if (!module) {
          // Classic worker: the Emscripten script defines BASIS on the worker's global scope.
          module = (async () => { importScripts(urls.script); return start(self.BASIS, urls.wasm); })();
          module.catch(() => { module = null; });
        }
        const result = transcode(await module, new Uint8Array(data), targets);
        self.postMessage({ id, ...result }, result.images.map((image) => image.buffer));
      } catch (e) { self.postMessage({ id, error: String(e?.message ?? e) }); }
    };
  } else {
    globalThis.SufficitGraphicsKtx2 = { transcode, start };
  }
})();
