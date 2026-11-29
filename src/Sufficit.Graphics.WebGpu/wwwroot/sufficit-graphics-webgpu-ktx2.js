// Purpose: KTX2 / Basis Universal textures for the Sufficit.Graphics WebGPU executor. Loads the Basis transcoder
//          (wwwroot/basis, fetched at build time from the pinned upstream release) the first time a KTX2 texture
//          appears, transcodes to the first GPU-compressed format the device supports from the table sent by C#, and
//          falls back to RGBA8 when none applies.
// Usage: imported lazily by sufficit-graphics-webgpu.js (createTexture with mime "image/ktx2").
// Last modified: 2026-11-29

const RGBA32 = 13; // basist::transcoder_texture_format::cTFRGBA32
let transcoder = null;

// The transcoder is an Emscripten module published as a classic script that defines BASIS.
function load() {
  transcoder ??= (async () => {
    const script = new URL("./basis/basis_transcoder.js", import.meta.url), binary = new URL("./basis/basis_transcoder.wasm", import.meta.url);
    const wasm = fetch(binary).then((r) => { if (!r.ok) throw new Error(`Basis transcoder not found (${r.status} ${binary.pathname}).`); return r.arrayBuffer(); });
    if (!globalThis.BASIS) await new Promise((ok, fail) => {
      const element = document.createElement("script");
      element.src = script.href;
      element.onload = ok;
      element.onerror = () => fail(new Error(`Basis transcoder not found (${script.pathname}).`));
      document.head.appendChild(element);
    });
    const module = await globalThis.BASIS({ wasmBinary: await wasm });
    module.initializeBasis();
    return module;
  })();
  // A failed load is retried by the next texture instead of failing forever.
  transcoder.catch(() => { transcoder = null; });
  return transcoder;
}

// Transcodes every mip level of a KTX2 file and returns the GPU texture. `formats` comes from C#, in order of preference:
// { feature, basis, format, blockBytes }.
export async function createKtx2Texture(executor, data, srgb, formats) {
  const module = await load();
  const device = executor.device;
  const file = new module.KTX2File(new Uint8Array(data.buffer, data.byteOffset, data.byteLength));
  try {
    if (!file.isValid()) throw new Error("not a valid KTX2 file");
    const width = file.getWidth(), height = file.getHeight(), levels = Math.max(1, file.getLevels());
    if (!file.startTranscoding()) throw new Error("the Basis transcoder could not start");
    // Block-compressed textures need a base size in whole 4x4 blocks; anything else is transcoded to RGBA8.
    const target = (width % 4 === 0 && height % 4 === 0 && formats.find((f) => device.features.has(f.feature))) || null;
    const basis = target ? target.basis : RGBA32;
    const images = [];
    for (let level = 0; level < levels; level++) {
      const pixels = new Uint8Array(file.getImageTranscodedSizeInBytes(level, 0, 0, basis));
      if (!file.transcodeImage(pixels, level, 0, 0, basis, 0, -1, -1)) throw new Error(`level ${level} could not be transcoded`);
      images.push(pixels);
    }
    const name = (target ? target.format : "rgba8unorm") + (srgb ? "-srgb" : "");
    // Uncompressed with a single level: build the mip chain on the GPU like any other image.
    const generate = !target && levels === 1;
    const count = generate ? Math.floor(Math.log2(Math.max(width, height))) + 1 : levels;
    const texture = device.createTexture({ size: [width, height], format: name, mipLevelCount: count,
      usage: GPUTextureUsage.TEXTURE_BINDING | GPUTextureUsage.COPY_DST | (generate ? GPUTextureUsage.RENDER_ATTACHMENT : 0) });
    for (let level = 0; level < levels; level++) {
      const w = Math.max(1, width >> level), h = Math.max(1, height >> level);
      // Compressed levels are copied in whole blocks: the physical size rounds up to the block size.
      const layout = target ? { bytesPerRow: Math.ceil(w / 4) * target.blockBytes, rowsPerImage: Math.ceil(h / 4) } : { bytesPerRow: w * 4, rowsPerImage: h };
      const size = target ? [Math.ceil(w / 4) * 4, Math.ceil(h / 4) * 4] : [w, h];
      device.queue.writeTexture({ texture, mipLevel: level }, images[level], layout, size);
    }
    if (generate) executor.mipmaps(texture, name, count);
    return texture;
  } finally { file.close(); file.delete(); }
}
