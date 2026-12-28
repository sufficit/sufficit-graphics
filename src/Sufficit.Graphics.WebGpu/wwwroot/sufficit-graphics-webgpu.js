// Purpose: thin WebGPU executor for Sufficit.Graphics. C# sends WGSL, resources by id and a binary
//          packet per frame; this module only creates GPU objects and replays the packet.
// Usage: imported by WebGpuRenderer (C#).
// Last modified: 2026-12-02 (raw texels and in-place texture updates; pixel readback of the output or the linear scene; an OffscreenCanvas keeps its size until the host reports one); 2026-12-01 (GPU culling of large instance sets, indirect draws; annotations posted by a host without a page; ambient occlusion pass; scene pipeline variants compiled asynchronously and ahead of time; passes from the packet's pass graph; WGSL hot reload; capture download; overdraw pipelines; texture size limit; debug labels and groups; device-lost recovery; GPU timestamp queries per pass)

import { annotationLayer, placeAnnotations } from "./sufficit-graphics-webgpu-annotations.js";
import { initWater, createReflectionPipeline, resizeWater, sceneMips, drawWater, drawRain, initBloom, resizeBloom, bloomPasses, initOcclusion, occlusionPass }
  from "./sufficit-graphics-webgpu-water.js";
import { initCulling, cullBuffers, writeCulling, cullPass } from "./sufficit-graphics-webgpu-culling.js";

const HDR = "rgba16float";
const wrap = (gl) => (gl === 33071 ? "clamp-to-edge" : gl === 33648 ? "mirror-repeat" : "repeat");
const bytes = (u8) => (u8.byteOffset % 4 === 0 ? u8 : u8.slice());
// Raw texels (Image.FromPixels): C# names the GPU format and the bytes per texel in the MIME type (RawTexels.Mime).
const rawTexels = (mime) => /^application\/x-sufficit-texels;format=([a-z0-9-]+);bpt=(\d+)$/.exec(mime ?? "");
// Texture formats as the readback header names them (PixelReadback): RGBA8, BGRA8 (a canvas), RGBA16F.
const READBACK_FORMATS = { "rgba8unorm": 0, "rgba8unorm-srgb": 0, "bgra8unorm": 1, "bgra8unorm-srgb": 1, "rgba16float": 2 };

// Set bits of a 32-bit word.
function bits(word) { let n = 0; for (let w = word >>> 0; w; w &= w - 1) n++; return n; }

export function isSupported() { return !!navigator.gpu; }

// Saves bytes built in C# (a frame capture) as a file download.
export function download(data, name) {
  const url = URL.createObjectURL(new Blob([data], { type: "application/octet-stream" }));
  const link = Object.assign(document.createElement("a"), { href: url, download: name });
  document.body.appendChild(link);
  link.click();
  link.remove();
  setTimeout(() => URL.revokeObjectURL(url), 10000);
}

// Facts only: C# decides what they mean and what to tell the user (WebGpuAvailability).
export async function probe() {
  const result = { api: !!navigator.gpu, secure: globalThis.isSecureContext === true, adapter: false,
    platform: navigator.userAgentData?.platform ?? navigator.platform ?? "", userAgent: navigator.userAgent ?? "", error: null };
  if (!result.api) return result;
  try { result.adapter = !!(await navigator.gpu.requestAdapter({ powerPreference: "high-performance" })); }
  catch (e) { result.error = String(e?.message ?? e); }
  return result;
}

// The adapter as one line (vendor, architecture, description); C# recognises mobile GPUs from it.
const describeAdapter = (info) => [info?.vendor, info?.architecture, info?.description].filter(Boolean).join(" ") || "webgpu";

// Facts only, before a device exists: the adapter's description and optional features. C# decides the quality from them
// (RenderQualityDecision): sample count, shadow map size, half precision. Null without an adapter.
export async function adapterFacts() {
  if (!navigator.gpu) return null;
  try {
    const adapter = await navigator.gpu.requestAdapter({ powerPreference: "high-performance" });
    return adapter ? { adapter: describeAdapter(adapter.info), features: [...adapter.features] } : null;
  } catch { return null; }
}

class Executor {
  constructor(device, adapterInfo, canvas, context, format, options, callbacks) {
    Object.assign(this, { device, adapterInfo, canvas, context, format, options, callbacks });
    this.adapter = describeAdapter(adapterInfo);
    this.samples = options.sampleCount === 1 ? 1 : 4;
    this.textures = []; this.materials = []; this.meshes = []; this.pipelines = [];
    // Scene pipelines per variant of the scene's shader features (see sceneShaderFeatures); this.pipelines is the table in use.
    this.pipelineArgs = []; this.variants = new Map(); this.sceneFeatures = null; this.activeFeatures = null; this.warmFeatures = null;
    this.module = device.createShaderModule({ code: options.shaders.scene });
    this.mipModule = device.createShaderModule({ code: options.shaders.mipmap });
    this.watchShader(this.module, "scene");
    this.watchShader(this.mipModule, "mipmap");
    this.globalsBuffer = device.createBuffer({ size: 4096, usage: GPUBufferUsage.UNIFORM | GPUBufferUsage.COPY_DST });
    const storage = (binding) => ({ binding, visibility: GPUShaderStage.VERTEX, buffer: { type: "read-only-storage" } });
    this.layout0 = device.createBindGroupLayout({ entries: [
      { binding: 0, visibility: GPUShaderStage.VERTEX | GPUShaderStage.FRAGMENT, buffer: { type: "uniform" } },
      storage(1), storage(2), storage(3), storage(4),
      { binding: 5, visibility: GPUShaderStage.FRAGMENT, texture: { sampleType: "depth", viewDimension: "2d-array" } },
      { binding: 6, visibility: GPUShaderStage.FRAGMENT, sampler: { type: "comparison" } },
      { binding: 7, visibility: GPUShaderStage.FRAGMENT, texture: { viewDimension: "cube" } },
      { binding: 8, visibility: GPUShaderStage.FRAGMENT, sampler: {} },
      { binding: 9, visibility: GPUShaderStage.FRAGMENT, texture: {} }, storage(10),
      { binding: 11, visibility: GPUShaderStage.FRAGMENT, texture: {} },
      { binding: 12, visibility: GPUShaderStage.FRAGMENT, texture: { sampleType: "depth", viewDimension: "2d-array" } },
      { binding: 13, visibility: GPUShaderStage.FRAGMENT, texture: { sampleType: "depth", viewDimension: "2d-array" } },
      // Local lights and their clusters (C# builds both; see LightClusters).
      { binding: 14, visibility: GPUShaderStage.FRAGMENT, buffer: { type: "read-only-storage" } },
      { binding: 15, visibility: GPUShaderStage.FRAGMENT, buffer: { type: "read-only-storage" } },
      // Transmissive shadows: the tint table and layers (see tintPasses).
      { binding: 16, visibility: GPUShaderStage.FRAGMENT, buffer: { type: "read-only-storage" } },
      // GPU-culled instance sets: their entries and the instances' world matrices (see cullPass).
      storage(17), storage(18)] });
    // Scene depth as decided by C# (reverse-Z: float depth, cleared to the far value, "greater" test).
    this.depthState = options.depth;
    this.envSampler = device.createSampler({ magFilter: "linear", minFilter: "linear", mipmapFilter: "linear", addressModeU: "clamp-to-edge", addressModeV: "clamp-to-edge" });
    this.envCube = device.createTexture({ size: [1, 1, 6], format: HDR, usage: GPUTextureUsage.TEXTURE_BINDING });
    this.envLut = device.createTexture({ size: [1, 1], format: HDR, usage: GPUTextureUsage.TEXTURE_BINDING });
    this.outputModule = device.createShaderModule({ code: options.shaders.output });
    this.watchShader(this.outputModule, "output");
    this.outputPipeline = device.createRenderPipeline({ layout: "auto", vertex: { module: this.outputModule, entryPoint: "vsOutput" },
      fragment: { module: this.outputModule, entryPoint: "fsOutput", targets: [{ format }] } });
    // Dynamic resolution: the output pass scales a smaller scene up to the canvas (fsOutputScaled), compiled on first use.
    this.outputScaledPipeline = null;
    // Output pipelines without the parts a frame does not reach (see outputVariant).
    this.outputVariants = new Map();
    // Reduced-resolution fog (fogPass): its pipeline is compiled on first use; a 1x1 stand-in is bound without it.
    this.fogPipeline = null; this.fog = null; this.fogGroup = null;
    this.fogStandIn = device.createTexture({ size: [1, 1], format: HDR, usage: GPUTextureUsage.TEXTURE_BINDING });
    this.shadowSize = options.shadowMapSize || 2048;
    // Shadow arrays are sized from the packet header (cascade layers; spot and point-light sizes and layers): see shadowTargets().
    this.shadowMap = null; this.pointShadowMap = null; this.spotShadowMap = null;
    // The shadow pass cannot sample the map it renders into: it binds a 1x1 stand-in instead.
    this.shadowStandIn = device.createTexture({ size: [1, 1, 1], format: "depth16unorm", usage: GPUTextureUsage.RENDER_ATTACHMENT | GPUTextureUsage.TEXTURE_BINDING });
    this.shadowSampler = device.createSampler({ compare: "less", magFilter: "linear", minFilter: "linear" });
    this.morphBuffer = device.createBuffer({ size: 16, usage: GPUBufferUsage.STORAGE | GPUBufferUsage.COPY_DST });
    const tex = (binding) => ({ binding, visibility: GPUShaderStage.FRAGMENT, texture: {} });
    this.layout1 = device.createBindGroupLayout({ entries: [
      { binding: 0, visibility: GPUShaderStage.FRAGMENT, buffer: { type: "uniform" } },
      { binding: 1, visibility: GPUShaderStage.FRAGMENT, sampler: {} }, tex(2), tex(3), tex(4), tex(5), tex(6),
      // Extension texture units and their samplers (C# assigns the material's extension maps to them).
      ...[7, 8, 9, 10, 11].map(tex), ...[12, 13, 14, 15, 16].map((binding) => ({ binding, visibility: GPUShaderStage.FRAGMENT, sampler: {} }))] });
    this.pipelineLayout = device.createPipelineLayout({ bindGroupLayouts: [this.layout0, this.layout1] });
    // Shadow passes share the globals; each pass reads its light projection at a dynamic offset in group 2.
    this.layout2 = device.createBindGroupLayout({ entries: [
      { binding: 0, visibility: GPUShaderStage.VERTEX, buffer: { type: "uniform", hasDynamicOffset: true, minBindingSize: 64 } }] });
    this.shadowPipelineLayout = device.createPipelineLayout({ bindGroupLayouts: [this.layout0, this.layout1, this.layout2] });
    // Tint passes also read their packet entry (opaque map and layer), in the second half of the pass buffer.
    this.layout2Tint = device.createBindGroupLayout({ entries: [
      { binding: 0, visibility: GPUShaderStage.VERTEX, buffer: { type: "uniform", hasDynamicOffset: true, minBindingSize: 64 } },
      { binding: 1, visibility: GPUShaderStage.FRAGMENT, buffer: { type: "uniform", hasDynamicOffset: true, minBindingSize: 16 } }] });
    const solid = (rgba) => { const t = device.createTexture({ size: [1, 1], format: "rgba8unorm", usage: GPUTextureUsage.TEXTURE_BINDING | GPUTextureUsage.COPY_DST });
      device.queue.writeTexture({ texture: t }, new Uint8Array(rgba), { bytesPerRow: 4 }, [1, 1]); return t.createView(); };
    this.white = solid([255, 255, 255, 255]);
    this.flatNormal = solid([128, 128, 255, 255]);
    // Bound while an encoded texture decodes (progressiveTextures), by material slot. Base colour has no alpha, so masked
    // and blended surfaces wait unseen; emissive is black, so nothing glows.
    const grey = solid([128, 128, 128, 0]);
    this.standIns = [grey, this.white, this.flatNormal, this.white, solid([0, 0, 0, 255])];
    this.standInOther = grey;
    this.defaultSampler = device.createSampler({ magFilter: "linear", minFilter: "linear", mipmapFilter: "linear", addressModeU: "repeat", addressModeV: "repeat" });
    this.objectBuffer = null; this.jointBuffer = null; this.weightBuffer = null; this.bindGroup0 = null;
    this.initCulling();
    initWater(this, options);
    initBloom(this, options);
    initOcclusion(this, options);
    this.frameBuffers = [];
    // Shadow map formats decided by C#: cascades and local (spot and point) lights; one solid and one masked pipeline each.
    this.shadowFormats = options.shadowFormats;
    const shadowPipelines = (format) => [
      device.createRenderPipeline({ layout: this.shadowPipelineLayout,
        vertex: { module: this.module, entryPoint: "vsShadow", buffers: this.vertexLayout() },
        primitive: { topology: "triangle-list", cullMode: "none" },
        depthStencil: { format, depthWriteEnabled: true, depthCompare: "less" } }),
      device.createRenderPipeline({ layout: this.shadowPipelineLayout,
        vertex: { module: this.module, entryPoint: "vsShadowMasked", buffers: this.vertexLayout() },
        fragment: { module: this.module, entryPoint: "fsShadowMasked", targets: [] },
        primitive: { topology: "triangle-list", cullMode: "none" },
        depthStencil: { format, depthWriteEnabled: true, depthCompare: "less" } })];
    this.shadowPipelines = { [this.shadowFormats.cascade]: shadowPipelines(this.shadowFormats.cascade) };
    this.shadowPipelines[this.shadowFormats.local] ??= shadowPipelines(this.shadowFormats.local);
    // Transmissive casters multiply the light they let through into a colour layer cleared to white.
    const multiply = { srcFactor: "zero", dstFactor: "src" };
    this.tintPipeline = device.createRenderPipeline({ layout: device.createPipelineLayout({ bindGroupLayouts: [this.layout0, this.layout1, this.layout2Tint] }),
      vertex: { module: this.module, entryPoint: "vsShadowTint", buffers: this.vertexLayout() },
      fragment: { module: this.module, entryPoint: "fsShadowTint", targets: [{ format: this.shadowFormats.tint, blend: { color: multiply, alpha: multiply } }] },
      primitive: { topology: "triangle-list", cullMode: "none" } });
    this.tintMap = null; this.tintActive = false;
    this.tintBuffer = device.createBuffer({ size: 256, usage: GPUBufferUsage.STORAGE | GPUBufferUsage.COPY_DST });
    this.shadowPassBuffer = null;
    this.stats = { draws: 0, fps: 0, frameBytes: 0 };
    this.initTiming();
    // A new executor (first start or after a lost device) has no object slots yet: its first packet must carry all of them.
    this.needFull = true;
    this.input();
    this.loop();
  }

  // GPU timing: C# owns the pass table (options.passKinds) and asks for timing per frame (header word 38). Every render pass
  // of a timed frame writes a begin and an end timestamp; the frame resolves them into a free buffer of a small ring that
  // is mapped without waiting, so results arrive a few frames late and a frame finding no free buffer is not timed.
  initTiming() {
    this.kinds = this.options.passKinds;
    if (!this.device.features.has("timestamp-query")) return;
    const capacity = this.options.timingQueries ?? 256;
    this.querySet = this.device.createQuerySet({ type: "timestamp", count: capacity, label: "pass timestamps" });
    this.resolveBuffer = this.device.createBuffer({ size: capacity * 8, usage: GPUBufferUsage.QUERY_RESOLVE | GPUBufferUsage.COPY_SRC, label: "timestamp resolve" });
    this.readbacks = Array.from({ length: this.options.timingRing ?? 3 }, () => ({ kinds: [], busy: false,
      buffer: this.device.createBuffer({ size: capacity * 8, usage: GPUBufferUsage.MAP_READ | GPUBufferUsage.COPY_DST, label: "timestamp readback" }) }));
  }

  // Begins a render pass of the given kind: timestamps when this frame is timed (until the query set is full) and, with
  // labels on, the kind's label (decided in C#) on the pass and one debug group per run of passes of the same kind.
  beginPass(encoder, kind, descriptor, compute = false) {
    if (this.options.labels) {
      const label = this.options.passLabels[kind];
      descriptor.label = label;
      if (this.group !== kind) { this.endGroup(encoder); encoder.pushDebugGroup(label); this.group = kind; }
    }
    const timing = this.timing;
    if (timing && timing.kinds.length * 2 < this.querySet.count) {
      const i = timing.kinds.length * 2;
      timing.kinds.push(kind);
      descriptor.timestampWrites = { querySet: this.querySet, beginningOfPassWriteIndex: i, endOfPassWriteIndex: i + 1 };
    }
    return compute ? encoder.beginComputePass(descriptor) : encoder.beginRenderPass(descriptor);
  }

  // GPU culling of large instance sets (C29): see sufficit-graphics-webgpu-culling.js.
  initCulling() { initCulling(this); }
  cullBuffers(sets, args, records) { return cullBuffers(this, sets, args, records); }
  writeCulling(packet, words, offset, sets, SET, args, runs) { writeCulling(this, packet, words, offset, sets, SET, args, runs); }
  cullPass(encoder, kind, sets) { cullPass(this, encoder, kind, sets); }

  // Closes the open pass debug group (before the frame's encoder finishes).
  endGroup(encoder) {
    if (this.group == null) return;
    encoder.popDebugGroup();
    this.group = null;
  }

  // After the frame's passes: resolve its timestamps into the chosen readback buffer.
  resolveTiming(encoder) {
    const timing = this.timing;
    if (!timing?.kinds.length) return;
    const n = timing.kinds.length * 2;
    encoder.resolveQuerySet(this.querySet, 0, n, this.resolveBuffer, 0);
    encoder.copyBufferToBuffer(this.resolveBuffer, 0, timing.buffer, 0, n * 8);
  }

  // After submit: map without waiting and keep the frame as raw (kind, nanoseconds) pairs for C# (GpuTimings).
  readTiming() {
    const timing = this.timing;
    this.timing = null;
    if (!timing?.kinds.length) return;
    timing.busy = true;
    const n = timing.kinds.length * 2;
    timing.buffer.mapAsync(GPUMapMode.READ, 0, n * 8).then(() => {
      const ticks = new BigUint64Array(timing.buffer.getMappedRange(0, n * 8));
      const raw = new Array(n);
      for (let i = 0; i < timing.kinds.length; i++) {
        raw[i * 2] = timing.kinds[i];
        raw[i * 2 + 1] = ticks[i * 2 + 1] > ticks[i * 2] ? Number(ticks[i * 2 + 1] - ticks[i * 2]) : 0;
      }
      timing.buffer.unmap();
      // The last frames, each behind a marker pair: passes that skip frames (far cascades) only show in a mean.
      (this.timingFrames ??= []).push([this.options.timingFrameMark, 0, ...raw]);
      if (this.timingFrames.length > this.options.timingFrames) this.timingFrames.shift();
      // Handed to C# once, with the next frame (dynamic resolution).
      this.freshGpuMs = raw.reduce((sum, value, i) => i % 2 ? sum + value : sum, 0) / 1e6;
    }).catch(() => {}).finally(() => { timing.busy = false; });
  }

  // Raw facts for C#, which decides the code, severity and wording (WebGpuDiagnostic). Repeats are forwarded at powers of
  // two with their count, so a failure on every frame costs a handful of interop calls.
  report(kind, message, detail = null, resource = -1, line = 0, column = 0) {
    const seen = (this.reported ??= new Map());
    const key = `${kind}|${detail}|${resource}|${message}`;
    if (seen.size > 1024) seen.clear();
    const count = (seen.get(key) ?? 0) + 1;
    seen.set(key, count);
    if ((count & (count - 1)) !== 0 || this.disposed) return;
    this.callbacks.invokeMethodAsync("OnDiagnostic", kind, String(message ?? ""), detail, resource, line, column, count).catch(() => {});
  }

  // WGSL compiler messages go to the console and, as facts, to C#.
  watchShader(module, name) {
    module.getCompilationInfo().then((info) => info.messages.forEach((m) => {
      console[m.type === "error" ? "error" : "warn"](`WGSL ${name} ${m.type} ${m.lineNum}:${m.linePos} ${m.message}`);
      this.report(`shader-${m.type}`, m.message, name, -1, m.lineNum, m.linePos);
    }));
  }

  // Pointer input in CSS pixels relative to the canvas. A DOM canvas feeds it from its own listeners; a worker host
  // (OffscreenCanvas, no events) calls the same methods through the api returned by create().
  pointerDown(x, y, button) { this.pointer = { last: [x, y], travelled: 0, button }; }

  pointerMove(x, y) {
    const p = this.pointer;
    if (!p?.last) return;
    const dx = x - p.last[0], dy = y - p.last[1];
    p.travelled += Math.abs(dx) + Math.abs(dy);
    if (this.options.interactive) this.callbacks.invokeMethodAsync("OnDrag", dx, dy);
    p.last = [x, y];
  }

  pointerUp(x, y, width, height) {
    const p = this.pointer;
    // A press released without dragging is a click: C# casts the ray and decides what was hit.
    if (p?.last && p.travelled < 4 && width > 0 && height > 0) this.callbacks.invokeMethodAsync("OnClick", x / width, y / height, p.button);
    this.pointer = null;
  }

  pointerCancel() { this.pointer = null; }

  wheel(delta) { if (this.options.interactive) this.callbacks.invokeMethodAsync("OnWheel", delta); }

  input() {
    const canvas = this.canvas;
    if (typeof HTMLCanvasElement === "undefined" || !(canvas instanceof HTMLCanvasElement)) return;
    // Removed when this executor is abandoned after a lost device (its successor listens on the same canvas).
    this.listening = new AbortController();
    const signal = this.listening.signal;
    const local = (e) => { const r = canvas.getBoundingClientRect(); return [e.clientX - r.left, e.clientY - r.top, r.width, r.height]; };
    canvas.addEventListener("pointerdown", (e) => { const [x, y] = local(e); this.pointerDown(x, y, e.button); canvas.setPointerCapture(e.pointerId); }, { signal });
    canvas.addEventListener("pointerup", (e) => this.pointerUp(...local(e)), { signal });
    canvas.addEventListener("pointercancel", () => this.pointerCancel(), { signal });
    canvas.addEventListener("pointermove", (e) => { const [x, y] = local(e); this.pointerMove(x, y); }, { signal });
    if (this.options.interactive) canvas.addEventListener("wheel", (e) => { e.preventDefault(); this.wheel(e.deltaY); }, { passive: false, signal });
  }

  resize() {
    // A worker host has no layout: it reports the CSS size and pixel ratio through api.resize(). Until it does, an
    // OffscreenCanvas keeps the size it was created with (clientWidth is undefined there, and NaN failed every frame).
    const host = this.hostSize ?? (this.canvas.clientWidth === undefined ? { width: this.canvas.width, height: this.canvas.height, ratio: 1 }
      : { width: this.canvas.clientWidth, height: this.canvas.clientHeight, ratio: globalThis.devicePixelRatio || 1 });
    this.appliedHostSize = host;
    // C# caps the pixel ratio (WebGpuViewOptions.MaxPixelRatio): phones report 2.5 or more.
    const full = Math.min(host.ratio, this.options.maxPixelRatio > 0 ? this.options.maxPixelRatio : Infinity);
    // Dynamic resolution may ask for a smaller backing store (header word 45, a fraction of the full ratio), never below
    // the minPixelRatio option C# sent; the compositor scales the canvas up to its CSS size, and pointer input, picking
    // and annotations stay in CSS pixels. The scale applied goes back to C# with every frame.
    const asked = this.canvasRequest > 0 && this.canvasRequest < 1 ? full * this.canvasRequest : full;
    const ratio = Math.min(full, Math.max(asked, this.options.minPixelRatio > 0 ? this.options.minPixelRatio : full));
    this.canvasScale = full > 0 ? ratio / full : 1;
    this.stats.pixelRatio = ratio;
    const w = Math.max(1, Math.round(host.width * ratio)), h = Math.max(1, Math.round(host.height * ratio));
    if (this.canvas.width === w && this.canvas.height === h && this.depth) return;
    this.canvas.width = w; this.canvas.height = h;
    // The render targets follow the size of the next packet (header words 43 and 44); until then, the canvas size.
    if (!this.depth) this.renderTargets(w, h);
  }

  // Render targets at the size the scene renders at: the canvas size, or the smaller size C# picked for dynamic resolution
  // (header words 43 and 44). Reallocated only when that size changes.
  renderTargets(w, h) {
    if (this.depth && this.depth.width === w && this.depth.height === h) return;
    this.depth?.destroy(); this.msaa?.destroy(); this.hdr?.destroy();
    // Sampled by the water shader (thickness behind the surface) through a read-only depth attachment.
    this.depth = this.device.createTexture({ size: [w, h], format: this.depthState.format, sampleCount: this.samples, usage: GPUTextureUsage.RENDER_ATTACHMENT | GPUTextureUsage.TEXTURE_BINDING });
    resizeWater(this, w, h);
    resizeBloom(this, w, h);
    // The occlusion target follows the render size; the next occlusion pass allocates it again.
    this.occlusion?.destroy(); this.occlusion = null; this.occlusionGroup = null;
    this.fog?.destroy(); this.fog = null; this.fogGroup = null;
    // Scene renders linear HDR; the output pass tone maps into the canvas.
    this.msaa = this.samples > 1 ? this.device.createTexture({ size: [w, h], format: HDR, sampleCount: this.samples, usage: GPUTextureUsage.RENDER_ATTACHMENT }) : null;
    this.hdr = this.device.createTexture({ size: [w, h], format: HDR, usage: GPUTextureUsage.RENDER_ATTACHMENT | GPUTextureUsage.TEXTURE_BINDING | GPUTextureUsage.COPY_SRC });
    // Group 0 binds the opaque scene copy (sceneColor) that resizeWater just replaced, so it must be rebuilt too, as the
    // native executor does in Resize. Keeping it made every frame after a resize submit a destroyed texture.
    this.outputGroup = null;
    this.bindGroup0 = null;
  }

  // After submission, send the actual texture and canvas dimensions. Reuse the stored fields on steady frames.
  reportRenderScale() {
    const host = this.appliedHostSize, state = this.lastRenderScale;
    const hostChanged = !!state && (state.host.width !== host.width || state.host.height !== host.height || state.host.ratio !== host.ratio);
    if (state) state.host = host;
    const sw = this.hdr.width, sh = this.hdr.height, cw = this.canvas.width, ch = this.canvas.height, ratio = this.stats.pixelRatio;
    if (state && state.sw === sw && state.sh === sh && state.cw === cw && state.ch === ch && state.ratio === ratio) return;
    this.lastRenderScale = { host, sw, sh, cw, ch, ratio };
    // The frame was already submitted. A subscriber failure must not trigger a full packet resend.
    return this.callbacks.invokeMethodAsync("OnRenderScaleChanged", sw, sh, cw, ch, ratio, hostChanged)
      .catch((error) => { if (!this.disposed) console.error("Sufficit.Graphics: render scale callback failed.", error); });
  }

  loop() {
    let last = performance.now(), frames = 0, clock = last, busy = false, pending = 0;
    const tick = async (now) => {
      if (this.disposed) return;
      this.frameRequest = requestAnimationFrame(tick);
      pending += Math.min(0.25, (now - last) / 1000); last = now;
      if (now - clock > 1000) { this.stats.fps = frames * 1000 / (now - clock); frames = 0; clock = now; }
      if (busy) return;
      busy = true;
      try {
        this.resize();
        const dt = pending; pending = 0;
        // A packet built before clear() refers to resources that no longer exist: drop it.
        const generation = this.generation;
        const started = performance.now();
        // Cached shadow maps were drawn with the stand-ins: redraw them once the last pending texture is in.
        if (this.texturesArrived && !this.decoding) { this.texturesArrived = false; this.needFull = true; }
        // Object slots are sent as deltas: after a dropped packet or a new buffer, ask C# for every slot.
        const full = this.needFull === true;
        // Frames per second counts drawn frames, not animation ticks (ticks keep arriving while C# builds a packet).
        let drawn = false;
        const draw = (packet) => {
          if (!this.disposed && generation === this.generation) { this.execute(packet); drawn = true; frames++; if (full) this.needFull = false; }
          else this.needFull = true;
        };
        // On WebAssembly a frame is two direct calls and the packet is read in place, without a copy. C# answers -1 when
        // it has to await something first (an asynchronous frame callback, an upload): that frame takes the slow path.
        const gpuMs = this.freshGpuMs ?? 0;
        this.freshGpuMs = 0;
        const size = this.frames ? this.frames.Frame(this.options.renderer, dt, this.canvas.width, this.canvas.height, full, this.canvasScale ?? 1, gpuMs) : -1;
        let received;
        if (size >= 0) {
          received = performance.now();
          if (size > 0) {
            const view = this.frames.Packet(this.options.renderer);
            try { draw(view._unsafe_create_view()); } finally { view.dispose(); }
          }
        } else {
          const packet = await this.callbacks.invokeMethodAsync("OnFrame", dt, this.canvas.width, this.canvas.height, full, this.canvasScale ?? 1);
          received = performance.now();
          if (packet && packet.byteLength) draw(bytes(packet));
        }
        // A callback can enter .NET and grow the WASM heap. Release the packet view above before notifying.
        const scaleChange = drawn && this.reportRenderScale();
        if (scaleChange) await scaleChange;
        // Annotation overlay: placements for this frame's camera, asked for only while the view has annotation elements.
        const layer = annotationLayer(this.canvas);
        if (layer && generation === this.generation) {
          if (size >= 0 && this.frames.Annotations) {
            const view = this.frames.Annotations(this.options.renderer);
            try { placeAnnotations(this.canvas, layer, view._unsafe_create_view()); } finally { view.dispose(); }
          } else placeAnnotations(this.canvas, layer, await this.callbacks.invokeMethodAsync("OnAnnotations"));
        } else if (this.annotationTarget && generation === this.generation) await this.postAnnotations(size >= 0);
        // Smoothed timings: C# frame (update + packet) and JS encoding/submission.
        this.stats.csharpMs = (this.stats.csharpMs ?? 0) * 0.9 + (received - started) * 0.1;
        this.stats.encodeMs = (this.stats.encodeMs ?? 0) * 0.9 + (performance.now() - received) * 0.1;
      } catch (e) {
        console.error(e); this.report("frame", e?.message ?? e);
        // A failed frame may have skipped object updates or shadow passes that C# counts as done: ask for everything.
        this.needFull = true;
      } finally { busy = false; }
    };
    this.frameRequest = requestAnimationFrame(tick);
  }

  // A host without a page (a worker) posts the placements C# computed to the page that owns the label elements
  // (WebGpuRenderer.SendAnnotations): the names when the list's version changed, then the placements when they changed.
  async postAnnotations(sync) {
    let data;
    if (sync && this.frames.Annotations) {
      const view = this.frames.Annotations(this.options.renderer);
      try { data = view.slice(); } finally { view.dispose(); }
    } else data = Float64Array.from(await this.callbacks.invokeMethodAsync("OnAnnotations"));
    const count = data[0] | 0, version = data.length > 1 + count * 4 ? data[1 + count * 4] : 0;
    const target = this.annotationTarget, renderer = this.options.renderer;
    if (version !== this.postedVersion) {
      const names = JSON.parse(await this.callbacks.invokeMethodAsync("OnAnnotationNames"));
      target.postMessage({ sufficitGraphics: "annotation-names", renderer, version, names });
      this.postedVersion = version;
      this.postedPlacements = null;
    }
    const last = this.postedPlacements;
    if (count === 0 || (last && last.length === data.length && last.every((value, i) => value === data[i]))) return;
    this.postedPlacements = data;
    const copy = data.slice();
    target.postMessage({ sufficitGraphics: "annotations", renderer, version, data: copy }, [copy.buffer]);
  }

  // width and height (when > 0) are the size C# decided to decode to: a texture larger than the device allows is halved.
  async createTexture(id, data, mime, srgb, wrapS, wrapT, nearest, label, width = 0, height = 0) {
    const sampler = this.device.createSampler({ addressModeU: wrap(wrapS), addressModeV: wrap(wrapT),
      magFilter: nearest ? "nearest" : "linear", minFilter: nearest ? "nearest" : "linear", mipmapFilter: "linear", maxAnisotropy: nearest ? 1 : 8 });
    const raw = rawTexels(mime);
    if (!raw && this.options.progressiveTextures) {
      const entry = this.textures[id] = { view: null, sampler, texture: null, pending: true };
      this.decoding = (this.decoding ?? 0) + 1;
      void this.finishTexture(id, entry, data, mime, srgb, label, width, height);
      return;
    }
    try {
      const texture = raw ? this.createRawTexture(data, raw[1], +raw[2], width, height)
        : mime === "image/ktx2" ? await this.createKtx2(data, srgb) : await this.createBitmapTexture(data, mime, srgb, width, height);
      if (label) texture.label = label;
      this.textures[id] = { view: texture.createView(), sampler, texture };
    } catch (e) {
      // One unreadable texture must not stop the scene: it is drawn white and the reason goes to the console.
      console.error(`Sufficit.Graphics: texture ${id} (${mime}) could not be created.`, e);
      this.report("texture", e?.message ?? e, mime, id);
      this.textures[id] = { view: this.white, sampler, texture: null };
    }
  }

  // Decodes in the background and rebinds the materials that use the texture. Never rejects. A texture released, or whose
  // scene or device went away meanwhile, is dropped.
  async finishTexture(id, entry, data, mime, srgb, label, width, height) {
    let texture = null;
    try {
      texture = mime === "image/ktx2" ? await this.createKtx2(data, srgb) : await this.createBitmapTexture(data, mime, srgb, width, height);
      if (label) texture.label = label;
    } catch (e) {
      if (!this.disposed && this.textures[id] === entry) {
        console.error(`Sufficit.Graphics: texture ${id} (${mime}) could not be created.`, e);
        this.report("texture", e?.message ?? e, mime, id);
      }
    }
    this.decoding--;
    if (this.disposed || this.textures[id] !== entry) texture?.destroy();
    else {
      Object.assign(entry, { view: texture ? texture.createView() : this.white, texture, pending: false });
      this.materialBindings?.forEach((binding, material) => { if (binding?.textureIds.includes(id)) this.bindMaterial(material); });
      this.texturesArrived = true;
    }
  }

  async createBitmapTexture(data, mime, srgb, width = 0, height = 0) {
    const resize = width > 0 && height > 0 ? { resizeWidth: width, resizeHeight: height, resizeQuality: "high" } : {};
    const bitmap = await createImageBitmap(new Blob([data], { type: mime }), { colorSpaceConversion: "none", premultiplyAlpha: "none", ...resize });
    const levels = Math.floor(Math.log2(Math.max(bitmap.width, bitmap.height))) + 1;
    const format = srgb ? "rgba8unorm-srgb" : "rgba8unorm";
    const texture = this.device.createTexture({ size: [bitmap.width, bitmap.height], format, mipLevelCount: levels,
      usage: GPUTextureUsage.TEXTURE_BINDING | GPUTextureUsage.COPY_DST | GPUTextureUsage.RENDER_ATTACHMENT });
    this.device.queue.copyExternalImageToTexture({ source: bitmap }, { texture }, [bitmap.width, bitmap.height]);
    this.mipmaps(texture, format, levels);
    return texture;
  }

  // Raw texels at the size and in the format C# decided, with a full mip chain built like a decoded image's.
  createRawTexture(data, format, texelBytes, width, height) {
    const levels = Math.floor(Math.log2(Math.max(width, height))) + 1;
    const texture = this.device.createTexture({ size: [width, height], format, mipLevelCount: levels,
      usage: GPUTextureUsage.TEXTURE_BINDING | GPUTextureUsage.COPY_DST | GPUTextureUsage.RENDER_ATTACHMENT });
    this.writeTexels(texture, data, texelBytes);
    return texture;
  }

  writeTexels(texture, data, texelBytes) {
    this.device.queue.writeTexture({ texture }, data, { bytesPerRow: texture.width * texelBytes, rowsPerImage: texture.height }, [texture.width, texture.height]);
    this.mipmaps(texture, texture.format, texture.mipLevelCount);
  }

  // A raw image edited in place (Image.SetPixels): the same texture gets the new texels, so materials keep their bind groups.
  updateTexture(id, data, mime, width, height) {
    const raw = rawTexels(mime), texture = this.textures[id]?.texture;
    if (!raw || !texture || texture.width !== width || texture.height !== height || texture.format !== raw[1]) {
      this.report("texture", `texture ${id} cannot be updated in place (${width}x${height}, ${mime})`, mime, id);
      return;
    }
    this.writeTexels(texture, data, +raw[2]);
  }

  // Pixel readback (WebGpuRenderer.ReadPixelsAsync): the next frame copies the region from its output (the canvas texture)
  // or its linear scene target in its own command encoder, then maps the buffer. Frames without a request check one field.
  readPixels(x, y, width, height, linear) {
    if (!linear) this.readableCanvas();
    return new Promise((resolve, reject) => (this.pixelRequests ??= []).push({ x, y, width, height, linear, resolve, reject }));
  }

  // A canvas texture can be copied only with COPY_SRC: asked for with the first request, so other apps pay nothing.
  readableCanvas() {
    if (this.canvasReadable) return;
    this.canvasReadable = true;
    this.context.configure({ device: this.device, format: this.format, alphaMode: "opaque",
      usage: GPUTextureUsage.RENDER_ATTACHMENT | GPUTextureUsage.COPY_SRC });
  }

  copyPixels(encoder) {
    const requests = this.pixelRequests;
    this.pixelRequests = null;
    return requests.map((request) => {
      const texture = request.linear ? this.hdr : this.context.getCurrentTexture();
      const x = Math.min(Math.max(0, request.x), texture.width), y = Math.min(Math.max(0, request.y), texture.height);
      const width = Math.max(0, Math.min(request.width > 0 ? request.width : texture.width, texture.width - x));
      const height = Math.max(0, Math.min(request.height > 0 ? request.height : texture.height, texture.height - y));
      const row = Math.ceil(width * (request.linear ? 8 : 4) / 256) * 256;
      const buffer = width && height ? this.device.createBuffer({ size: row * height, usage: GPUBufferUsage.COPY_DST | GPUBufferUsage.MAP_READ }) : null;
      if (buffer) encoder.copyTextureToBuffer({ texture, origin: [x, y] }, { buffer, bytesPerRow: row, rowsPerImage: height }, [width, height]);
      return { request, buffer, header: [width, height, row, READBACK_FORMATS[texture.format] ?? 0xFFFFFFFF] };
    });
  }

  // After the submit: each request resolves with the 16-byte header and the padded rows (C# unpacks them).
  finishPixels(reads) {
    for (const { request, buffer, header } of reads) {
      const reply = (rows) => {
        const out = new Uint8Array(16 + (rows?.byteLength ?? 0));
        new Uint32Array(out.buffer, 0, 4).set(header);
        if (rows) out.set(rows, 16);
        request.resolve(out);
      };
      if (!buffer) { reply(null); continue; }
      buffer.mapAsync(GPUMapMode.READ).then(() => {
        reply(new Uint8Array(buffer.getMappedRange()));
        buffer.unmap(); buffer.destroy();
      }, (e) => { buffer.destroy(); request.reject(e); });
    }
  }

  // KTX2 needs the Basis transcoder: its module and binary are only downloaded when the first such texture appears.
  async createKtx2(data, srgb) {
    const { createKtx2Texture } = await import("./sufficit-graphics-webgpu-ktx2.js");
    return createKtx2Texture(this, data, srgb, this.options.compressedTextures ?? []);
  }

  mipmaps(texture, format, levels, layers = 1) {
    this.mipPipelines ??= {};
    const pipeline = this.mipPipelines[format] ??= this.device.createRenderPipeline({ layout: "auto",
      vertex: { module: this.mipModule, entryPoint: "vs" }, fragment: { module: this.mipModule, entryPoint: "fs", targets: [{ format }] } });
    const sampler = this.mipSampler ??= this.device.createSampler({ minFilter: "linear", magFilter: "linear" });
    const encoder = this.device.createCommandEncoder();
    const view = (level, layer) => texture.createView({ dimension: "2d", baseMipLevel: level, mipLevelCount: 1, baseArrayLayer: layer, arrayLayerCount: 1 });
    for (let layer = 0; layer < layers; layer++)
      for (let level = 1; level < levels; level++) {
        const group = this.device.createBindGroup({ layout: pipeline.getBindGroupLayout(0), entries: [
          { binding: 0, resource: view(level - 1, layer) }, { binding: 1, resource: sampler }] });
        const pass = encoder.beginRenderPass({ colorAttachments: [{ view: view(level, layer), loadOp: "clear", storeOp: "store" }] });
        pass.setPipeline(pipeline); pass.setBindGroup(0, group); pass.draw(3); pass.end();
      }
    this.device.queue.submit([encoder.finish()]);
  }

  createMaterial(id, uniform, textureIds, label) {
    // An edited material is created again under its id: the previous uniform buffer goes.
    (this.materialBuffers ??= [])[id]?.destroy();
    const buffer = this.device.createBuffer({ size: uniform.byteLength, usage: GPUBufferUsage.UNIFORM | GPUBufferUsage.COPY_DST, label: label ?? undefined });
    this.materialBuffers[id] = buffer;
    this.device.queue.writeBuffer(buffer, 0, bytes(uniform));
    // C# may reuse the array it passed: keep a copy for the textures that arrive later.
    (this.materialBindings ??= [])[id] = { buffer, textureIds: Array.from(textureIds), label };
    this.bindMaterial(id);
  }

  bindMaterial(id) {
    const { buffer, textureIds, label } = this.materialBindings[id];
    const bound = (slot) => { const t = this.textures[textureIds[slot]]; return !t || t.pending ? this.standIns[slot] ?? this.standInOther : t.view; };
    const view = (slot) => (textureIds[slot] >= 0 ? bound(slot) : slot === 2 ? this.flatNormal : this.white);
    const sampler = this.textures[textureIds[0]]?.sampler ?? this.defaultSampler;
    this.materials[id] = this.device.createBindGroup({ layout: this.layout1, label: label ?? undefined, entries: [
      { binding: 0, resource: { buffer } }, { binding: 1, resource: sampler },
      ...[0, 1, 2, 3, 4].map((slot) => ({ binding: slot + 2, resource: view(slot) })),
      ...[5, 6, 7, 8, 9].map((slot) => ({ binding: slot + 2, resource: view(slot) })),
      ...[5, 6, 7, 8, 9].map((slot) => ({ binding: slot + 7, resource: this.textures[textureIds[slot]]?.sampler ?? this.defaultSampler }))] });
  }

  // Same textures, new uniform: the bind group stays.
  updateMaterial(id, uniform) { this.device.queue.writeBuffer(this.materialBuffers[id], 0, bytes(uniform)); }

  createMesh(id, positions, normals, uvs, colors, joints, weights, tangents, indices, indexCount, label) {
    const buffer = (data, usage) => { const u8 = bytes(data); const b = this.device.createBuffer({ size: Math.max(4, (u8.byteLength + 3) & ~3), usage: usage | GPUBufferUsage.COPY_DST, label: label ?? undefined });
      this.device.queue.writeBuffer(b, 0, u8, 0, u8.byteLength & ~3); return b; };
    const V = GPUBufferUsage.VERTEX;
    this.meshes[id] = { vertex: [positions, normals, uvs, colors, joints, weights, tangents].map((d) => buffer(d, V)), index: buffer(indices, GPUBufferUsage.INDEX), indexCount };
  }

  vertexLayout() {
    const attr = (location, format, stride) => ({ arrayStride: stride, attributes: [{ shaderLocation: location, offset: 0, format }] });
    return [attr(0, "float32x3", 12), attr(1, "float32x3", 12), attr(2, "float32x4", 16),
      attr(3, "float32x4", 16), attr(4, "float32x4", 16), attr(5, "float32x4", 16), attr(6, "float32x4", 16)];
  }

  createMorph(data) {
    const u8 = bytes(data);
    this.morphBuffer.destroy();
    this.morphBuffer = this.device.createBuffer({ size: Math.max(16, u8.byteLength), usage: GPUBufferUsage.STORAGE | GPUBufferUsage.COPY_DST });
    if (u8.byteLength) this.device.queue.writeBuffer(this.morphBuffer, 0, u8);
    this.bindGroup0 = null;
  }

  // overdraw: the Overdraw debug view (C# recreates every pipeline with it): add one per shaded fragment, no depth test.
  // features: the material's shader features (ShaderFeatures in C#), or-ed with the scene's (header word 41). Before
  // the first packet of a load nothing is compiled; afterwards a new pipeline is compiled at once for the features in
  // use (it is drawn this frame) and in the background for the other prepared variants. Mirror pipelines keep every
  // feature.
  createPipeline(id, blend, cull, topology, mask, label, overdraw = false, features = 0xFFFFFFFF) {
    createReflectionPipeline(this, id, blend, cull, topology);
    const args = this.pipelineArgs[id] = [blend, cull, topology, mask, label, overdraw, features];
    for (const variant of this.variants.values()) {
      if (variant.table === this.pipelines) variant.table[id] = this.buildPipeline(args, variant.features);
      else { variant.table[id] = undefined; this.compileVariant(variant); }
    }
  }

  // Scene pipelines are kept per variant of the scene's shader features (header word 41): one table per value, indexed by
  // pipeline id. When the word changes, the variant is compiled with createRenderPipelineAsync while the frame keeps
  // drawing with the pipelines in use, and swapped in once every pipeline is ready; a ready variant with more features
  // (prepared ahead of time, or the one in use when features turn off) is used meanwhile, since a set bit only adds code
  // that has no effect. likely (header word 42) names bits that may turn on soon: their variant is prepared in the
  // background. Only the first packet after a load compiles synchronously (nothing was drawn yet).
  sceneShaderFeatures(scene, likely) {
    if (this.activeFeatures === null) {
      const variant = this.variant(scene);
      const started = performance.now();
      this.pipelineArgs.forEach((args, id) => { if (args) variant.table[id] = this.buildPipeline(args, scene); });
      this.reportCompile(variant, performance.now() - started, false);
      this.activate(variant);
    } else if (scene !== this.sceneFeatures) {
      this.sceneFeatures = scene;
      this.compileVariant(this.variant(scene));
      this.choose();
    }
    this.sceneFeatures = scene;
    const warm = (scene | likely) >>> 0;
    if (warm !== this.warmFeatures) {
      this.warmFeatures = warm;
      if (warm !== scene) this.compileVariant(this.variant(warm));
    }
  }

  variant(features) {
    let variant = this.variants.get(features);
    if (!variant) this.variants.set(features, variant = { features, table: [], pending: 0, started: 0 });
    variant.used = performance.now();
    return variant;
  }

  // A variant is ready when every pipeline id has its compiled pipeline.
  ready(variant) { return variant.pending === 0 && this.pipelineArgs.every((args, id) => !args || variant.table[id]); }

  // Starts the asynchronous compilation of the pipelines a variant lacks.
  compileVariant(variant) {
    this.pipelineArgs.forEach((args, id) => {
      if (!args || variant.table[id] || variant.compiling?.[id] === args) return;
      (variant.compiling ??= [])[id] = args;
      if (variant.pending++ === 0) variant.started = performance.now();
      const done = (pipeline) => {
        variant.pending--;
        const current = this.variants.get(variant.features) === variant;
        // A pipeline replaced (createPipeline) or a cleared scene meanwhile: the stale result is dropped.
        if (variant.compiling[id] === args) {
          variant.compiling[id] = undefined;
          if (current && this.pipelineArgs[id] === args) variant.table[id] = pipeline;
        }
        if (current && variant.pending === 0 && this.ready(variant)) { this.reportCompile(variant, performance.now() - variant.started, true); this.choose(); }
      };
      this.device.createRenderPipelineAsync(this.pipelineDescriptor(args, variant.features)).then(done,
        // An invalid descriptor: compile synchronously so the validation error is reported as usual.
        () => done(this.buildPipeline(args, variant.features)));
    });
  }

  // Draws with the exact variant of the scene's features when it is ready, otherwise with the smallest ready variant
  // that includes them, otherwise with the pipelines in use. Unused variants beyond four are released.
  choose() {
    if (this.disposed || this.sceneFeatures === null) return;
    const scene = this.sceneFeatures;
    let best = null;
    for (const variant of this.variants.values()) {
      if ((variant.features & scene) >>> 0 !== scene || !this.ready(variant)) continue;
      if (!best || bits(variant.features) < bits(best.features)) best = variant;
    }
    if (best && best.table !== this.pipelines) this.activate(best);
    if (this.variants.size > 4) {
      const keep = new Set([this.activeFeatures, scene, this.warmFeatures]);
      [...this.variants.values()].filter((v) => !keep.has(v.features) && v.pending === 0).sort((a, b) => a.used - b.used)
        .slice(0, this.variants.size - 4).forEach((v) => this.variants.delete(v.features));
    }
  }

  activate(variant) {
    this.activeFeatures = variant.features;
    this.pipelines = variant.table;
    variant.used = performance.now();
  }

  // Compile time per variant, as a fact for C# (WebGpuDiagnosticCode.PipelinesCompiled and the graphics.pipelines.compile
  // histogram): pipelines, features, milliseconds and whether it was compiled in the background.
  reportCompile(variant, ms, background) {
    const count = this.pipelineArgs.filter(Boolean).length;
    if (!count || this.disposed) return;
    this.callbacks.invokeMethodAsync("OnDiagnostic", "pipelines", String(count), `0x${variant.features.toString(16)}`, -1, Math.round(ms), background ? 1 : 0, 1)
      .catch(() => {});
  }

  buildPipeline(args, scene) { return this.device.createRenderPipeline(this.pipelineDescriptor(args, scene)); }

  pipelineDescriptor([blend, cull, topology, mask, label, overdraw, features], scene) {
    // Alpha-to-coverage needs MSAA: the executor knows its sample count, C# only flags masked materials.
    const coverage = !!mask && this.samples > 1;
    const add = { srcFactor: "one", dstFactor: "one" };
    return {
      label: label ?? undefined,
      layout: this.pipelineLayout,
      // Bit 12 is ShaderFeatures.StillVertices.
      vertex: { module: this.module, entryPoint: "vs", constants: { stillVertices: (features >>> 12) & 1 }, buffers: this.vertexLayout() },
      fragment: { module: this.module, entryPoint: "fs", constants: { alphaToCoverage: coverage ? 1 : 0, features: (features | scene) >>> 0 }, targets: [{ format: HDR, blend: overdraw
        ? { color: add, alpha: add } : blend ? {
        color: { srcFactor: "src-alpha", dstFactor: "one-minus-src-alpha" }, alpha: { srcFactor: "one", dstFactor: "one-minus-src-alpha" } } : undefined }] },
      primitive: { topology, cullMode: cull && topology === "triangle-list" ? "back" : "none", frontFace: "ccw",
        stripIndexFormat: topology === "line-strip" ? "uint32" : undefined },
      depthStencil: { format: this.depthState.format, depthWriteEnabled: !blend && !overdraw, depthCompare: overdraw ? "always" : this.depthState.compare },
      multisample: { count: this.samples, alphaToCoverageEnabled: coverage },
    };
  }

  ensureGlobals(size) {
    if (this.globalsBuffer.size >= size) return;
    this.globalsBuffer.destroy();
    this.globalsBuffer = this.device.createBuffer({ size, usage: GPUBufferUsage.UNIFORM | GPUBufferUsage.COPY_DST });
    this.bindGroup0 = null; this.outputGroup = null; this.occlusionGroup = null;
  }

  // Shadow arrays sized from the header: cascade layers at the configured size, point-light faces at their own size. C#
  // allocates them lazily: 0 layers releases an array, and the scene binds the 1x1 stand-in in its place (shadowView).
  shadowTargets(cascadeLayers, pointSize, pointLayers, spotSize, spotLayers) {
    const usage = GPUTextureUsage.RENDER_ATTACHMENT | GPUTextureUsage.TEXTURE_BINDING;
    const target = (texture, width, layers, format) => {
      if (!layers) {
        if (!texture) return null;
        texture.destroy();
        this.bindGroup0 = null; this.outputGroup = null;
        return null;
      }
      if (texture && texture.width === width && texture.depthOrArrayLayers === layers) return texture;
      texture?.destroy();
      this.bindGroup0 = null; this.outputGroup = null;
      return this.device.createTexture({ size: [width, width, layers], format, usage });
    };
    this.shadowMap = target(this.shadowMap, this.shadowSize, cascadeLayers, this.shadowFormats.cascade);
    this.pointShadowMap = target(this.pointShadowMap, pointSize, pointLayers, this.shadowFormats.local);
    this.spotShadowMap = target(this.spotShadowMap, spotSize, spotLayers, this.shadowFormats.local);
  }

  // A shadow array as bound by the scene: the stand-in while it is not allocated.
  shadowView(texture) {
    return (texture ?? this.shadowStandIn).createView({ dimension: "2d-array" });
  }

  // Replays one shadow pass's casters (graphPass begins the pass and binds its groups); masked casters cut their
  // silhouette with the masked pipeline and their material.
  shadowDraws(pass, pipelines, words, o, count, SHADOW_DRAW) {
    let pipeline = -1;
    for (let i = 0; i < count; i++, o += SHADOW_DRAW) {
      const [p, m, mat, first, instances] = [words[o], words[o + 1], words[o + 2], words[o + 3], words[o + 4]];
      if (p !== pipeline) { pass.setPipeline(pipelines[p]); pipeline = p; }
      pass.setBindGroup(1, this.materials[p ? mat : 0]);
      const g = this.meshes[m];
      g.vertex.forEach((b, slot) => pass.setVertexBuffer(slot, b));
      pass.setIndexBuffer(g.index, "uint32");
      if (instances === 0xFFFFFFFF) pass.drawIndexedIndirect(this.argsBuffer, first * 20);
      else pass.drawIndexed(g.indexCount, instances, 0, 0, first);
    }
  }

  // Transmissive shadows: tint layers sized from the header, and the buffer the scene shader reads them from (table, then
  // the layers row by row). A replaced buffer rebuilds the scene bind groups.
  // A size of 0 releases the layers and shrinks the buffer back (C# decides when, see ShadowResidency).
  tintTargets(size, layers, TINT_TABLE) {
    if (!size) {
      if (!this.tintMap) return false;
      this.tintMap.destroy();
      this.tintMap = null;
      this.tintBuffer.destroy();
      this.tintBuffer = this.device.createBuffer({ size: 256, usage: GPUBufferUsage.STORAGE | GPUBufferUsage.COPY_DST });
      return true;
    }
    if (!layers) return false;
    if (!this.tintMap || this.tintMap.width !== size || this.tintMap.depthOrArrayLayers < layers) {
      this.tintMap?.destroy();
      this.tintMap = this.device.createTexture({ size: [size, size, layers], format: this.shadowFormats.tint, usage: GPUTextureUsage.RENDER_ATTACHMENT | GPUTextureUsage.COPY_SRC });
    }
    const bytes = TINT_TABLE * 4 + this.tintMap.depthOrArrayLayers * size * size * 4;
    if (this.tintBuffer.size >= bytes) return false;
    this.tintBuffer.destroy();
    this.tintBuffer = this.device.createBuffer({ size: bytes, usage: GPUBufferUsage.STORAGE | GPUBufferUsage.COPY_DST });
    return true;
  }

  // Replays one shadow pass's transmissive casters into its tint layer (they test against the opaque maps in the shader).
  tintDraws(pass, words, o, count, SHADOW_DRAW) {
    pass.setPipeline(this.tintPipeline);
    for (let i = 0; i < count; i++, o += SHADOW_DRAW) {
      const [m, mat, first, instances] = [words[o + 1], words[o + 2], words[o + 3], words[o + 4]];
      pass.setBindGroup(1, this.materials[mat]);
      const g = this.meshes[m];
      g.vertex.forEach((b, slot) => pass.setVertexBuffer(slot, b));
      pass.setIndexBuffer(g.index, "uint32");
      pass.drawIndexed(g.indexCount, instances, 0, 0, first);
    }
  }

  // Replays the pass graph (C# PassGraph, last in the packet): draw passes generically, the named operations (scene copy,
  // tint copy, bloom, ambient occlusion, output) through their own code. L holds the section offsets in words and the entry sizes.
  runGraph(encoder, packet, words, L) {
    const hdrView = this.hdr.createView();
    for (let e = 0, o = L.graph; e < L.passes; e++, o += L.PASS) {
      switch (words[o]) {
        case 0: this.graphPass(encoder, packet, words, o, L, hdrView); break;
        case 1:
          encoder.copyTextureToTexture({ texture: this.hdr }, { texture: this.sceneColor }, [this.hdr.width, this.hdr.height]);
          sceneMips(this, encoder);
          break;
        case 2:
          encoder.copyTextureToBuffer({ texture: this.tintMap }, { buffer: this.tintBuffer, offset: L.TINT_TABLE * 4, bytesPerRow: L.tintSize * 4, rowsPerImage: L.tintSize },
            [L.tintSize, L.tintSize, L.tintLayers]);
          break;
        case 3: bloomPasses(this, encoder, words[o + 17]); break;
        case 4: this.outputPass(encoder, hdrView, words[o + 17]); break;
        case 5: occlusionPass(this, encoder, words[o + 17]); break;
        case 7: this.fogPass(encoder, words[o + 17]); break;
        case 6: this.cullPass(encoder, words[o + 1], words[o + 17]); break;
      }
    }
  }

  // One draw pass of the graph: attachments (target, layer, load and store), bind group roles, then the slice of its draw
  // list with its pipeline table. Word meanings are documented in PassGraph (C#).
  graphPass(encoder, packet, words, o, L, hdrView) {
    const [color, colorLayer, colorFlags, depth, depthLayer, depthFlags] = [words[o + 2], words[o + 3], words[o + 4], words[o + 5], words[o + 6], words[o + 7]];
    const layer = (texture, i) => texture.createView({ dimension: "2d", baseArrayLayer: i, arrayLayerCount: 1 });
    const load = colorFlags & 1 ? "load" : "clear";
    const colorAttachments = color === 1 ? [{ view: this.msaa ? this.msaa.createView() : hdrView, resolveTarget: this.msaa ? hdrView : undefined,
      clearValue: { r: 0, g: 0, b: 0, a: 0 }, loadOp: load, storeOp: this.msaa && colorFlags & 4 ? "discard" : "store" }]
      : color === 2 || color === 3 ? [{ view: color === 2 ? this.reflection.createView() : layer(this.tintMap, colorLayer),
        clearValue: colorFlags & 2 ? { r: 1, g: 1, b: 1, a: 1 } : { r: 0, g: 0, b: 0, a: 0 }, loadOp: load, storeOp: "store" }] : [];
    const descriptor = { colorAttachments };
    if (depth) {
      const view = depth === 1 ? this.depth.createView() : depth === 2 ? this.reflectionDepth.createView()
        : layer(depth === 3 ? this.shadowMap : depth === 4 ? this.spotShadowMap : this.pointShadowMap, depthLayer);
      descriptor.depthStencilAttachment = depthFlags & 2 ? { view, depthReadOnly: true } : { view, depthClearValue: L.f32[o + 8],
        depthLoadOp: depthFlags & 1 ? "load" : "clear", depthStoreOp: depthFlags & 4 ? "discard" : "store" };
    }
    const pass = this.beginPass(encoder, words[o + 1], descriptor);
    const extras = words[o + 16];
    if (extras & 1) drawWater(this, pass, packet, words, L.water, L.waters, L.WATER);
    pass.setBindGroup(0, words[o + 9] === 1 ? this.bindGroup0Shadow : words[o + 9] === 2 ? this.bindGroup0Reflection : this.bindGroup0);
    const slot = words[o + 11] * 256;
    if (words[o + 10] === 1) { pass.setBindGroup(1, this.materials[0]); pass.setBindGroup(2, this.shadowPassGroup, [slot]); }
    else if (words[o + 10] === 2) pass.setBindGroup(2, this.tintPassGroup, [slot, slot]);
    const [table, list, first, count] = [words[o + 12], words[o + 13], words[o + 14], words[o + 15]];
    if (list === 1 || list === 3) this.drawList(pass, words, (list === 3 ? L.reflection : L.draws) + first * L.DRAW, count, L.DRAW,
      table === 1 ? this.reflectionPipelines : this.pipelines);
    else if (list === 2) this.shadowDraws(pass, this.shadowPipelines[table === 2 ? this.shadowFormats.cascade : this.shadowFormats.local], words,
      L.shadows + first * L.SHADOW_DRAW, count, L.SHADOW_DRAW);
    else if (list === 4) this.tintDraws(pass, words, L.tint + first * L.SHADOW_DRAW, count, L.SHADOW_DRAW);
    if (extras & 2) drawRain(this, pass, L.rain);
    pass.end();
  }

  // Fog at a reduced resolution: C# decides whether it runs and its divisor (pass graph argument); the executor keeps an
  // rgba16float target of that size (in-scattering, transmittance) that the output pass reads.
  fogPass(encoder, scale) {
    const device = this.device, divisor = Math.max(1, scale);
    const w = Math.ceil(this.hdr.width / divisor), h = Math.ceil(this.hdr.height / divisor);
    if (!this.fog || this.fog.width !== w || this.fog.height !== h) {
      this.fog?.destroy();
      this.fog = device.createTexture({ size: [w, h], format: HDR, usage: GPUTextureUsage.RENDER_ATTACHMENT | GPUTextureUsage.TEXTURE_BINDING });
      this.outputGroup = null;
    }
    this.fogPipeline ??= device.createRenderPipeline({ layout: "auto", vertex: { module: this.outputModule, entryPoint: "vsOutput" },
      fragment: { module: this.outputModule, entryPoint: "fsFog", targets: [{ format: HDR }] } });
    // Whatever replaces a resource both passes bind drops the output group; the output pass drops this one when it rebuilds its own.
    if (!this.outputGroup) this.fogGroup = null;
    this.fogGroup ??= [
      device.createBindGroup({ layout: this.fogPipeline.getBindGroupLayout(0), entries: [{ binding: 0, resource: { buffer: this.globalsBuffer } },
        { binding: 5, resource: this.shadowView(this.shadowMap) }, { binding: 6, resource: this.shadowSampler },
        { binding: 12, resource: this.shadowView(this.pointShadowMap) }, { binding: 13, resource: this.shadowView(this.spotShadowMap) },
        { binding: 14, resource: { buffer: this.localLightBuffer } }, { binding: 15, resource: { buffer: this.clusterBuffer } }] }),
      device.createBindGroup({ layout: this.fogPipeline.getBindGroupLayout(1), entries: [{ binding: 1, resource: this.depth.createView() }] })];
    const pass = this.beginPass(encoder, this.kinds.fog, { colorAttachments: [{ view: this.fog.createView(), loadOp: "clear", storeOp: "store" }] });
    pass.setPipeline(this.fogPipeline);
    pass.setBindGroup(0, this.fogGroup[0]);
    pass.setBindGroup(1, this.fogGroup[1]);
    pass.draw(3);
    pass.end();
  }

  // The output pass: fog, ambient occlusion (from the occlusion target), bloom composite and tone mapping into the canvas.
  // A scene rendered below the canvas size (dynamic resolution) is scaled up by the fsOutputScaled entry point.
  // skips names the parts of the shader the frame does not reach (C# PassGraph): the pipeline without them is compiled in
  // the background, and the complete one draws the same image until it is ready.
  outputVariant(scaled, skips, complete) {
    if (!skips) return complete;
    const key = `${scaled ? 1 : 0}:${skips}`, variants = this.outputVariants;
    if (!variants.has(key)) {
      variants.set(key, null);
      this.device.createRenderPipelineAsync({ layout: "auto", vertex: { module: this.outputModule, entryPoint: scaled ? "vsOutputScaled" : "vsOutput" },
        fragment: { module: this.outputModule, entryPoint: scaled ? "fsOutputScaled" : "fsOutput", constants: { outputSkips: skips }, targets: [{ format: this.format }] } })
        .then((pipeline) => variants.set(key, pipeline), (error) => { if (!this.disposed) console.warn("Output pipeline variant failed; the complete one stays in use.", error); });
    }
    return variants.get(key) ?? complete;
  }

  outputPass(encoder, hdrView, skips = 0) {
    const device = this.device;
    const scaled = this.hdr.width !== this.canvas.width || this.hdr.height !== this.canvas.height;
    if (scaled) this.outputScaledPipeline ??= device.createRenderPipeline({ layout: "auto", vertex: { module: this.outputModule, entryPoint: "vsOutputScaled" },
      fragment: { module: this.outputModule, entryPoint: "fsOutputScaled", targets: [{ format: this.format }] } });
    const pipeline = this.outputVariant(scaled, skips, scaled ? this.outputScaledPipeline : this.outputPipeline);
    // Each pipeline has its own automatic layout, so its own bind groups.
    if (this.outputGroup && this.outputGroup.pipeline !== pipeline) this.outputGroup = null;
    if (!this.outputGroup) this.fogGroup = null;
    this.outputGroup ??= Object.assign([
      device.createBindGroup({ layout: pipeline.getBindGroupLayout(0), entries: [{ binding: 0, resource: { buffer: this.globalsBuffer } },
        { binding: 5, resource: this.shadowView(this.shadowMap) }, { binding: 6, resource: this.shadowSampler },
        { binding: 7, resource: this.envCube.createView({ dimension: "cube" }) }, { binding: 8, resource: this.envSampler },
        { binding: 12, resource: this.shadowView(this.pointShadowMap) },
        { binding: 13, resource: this.shadowView(this.spotShadowMap) },
        { binding: 14, resource: { buffer: this.localLightBuffer } }, { binding: 15, resource: { buffer: this.clusterBuffer } }] }),
      device.createBindGroup({ layout: pipeline.getBindGroupLayout(1), entries: [{ binding: 0, resource: hdrView },
        { binding: 1, resource: this.depth.createView() }, { binding: 2, resource: this.bloom.createView({ baseMipLevel: 0, mipLevelCount: 1 }) },
        { binding: 3, resource: (this.occlusion ?? this.occlusionStandIn).createView() },
        { binding: 4, resource: (this.fog ?? this.fogStandIn).createView() }] })], { pipeline });
    const output = this.beginPass(encoder, this.kinds.output, { colorAttachments: [{ view: this.context.getCurrentTexture().createView(), loadOp: "clear", storeOp: "store" }] });
    output.setPipeline(pipeline);
    output.setBindGroup(0, this.outputGroup[0]);
    output.setBindGroup(1, this.outputGroup[1]);
    output.draw(3);
    output.end();
  }

  ensureStorage(name, size) {
    const current = this[name];
    if (current && current.size >= size) return false;
    current?.destroy();
    this[name] = this.device.createBuffer({ size: Math.max(256, 1 << Math.ceil(Math.log2(size))), usage: GPUBufferUsage.STORAGE | GPUBufferUsage.COPY_DST });
    return true;
  }

  // Replays draws [from, from + count) with the given pipeline table, skipping redundant state changes.
  drawList(pass, words, from, count, DRAW, pipelines) {
    let pipeline = -1, material = -1, mesh = -1;
    for (let i = 0, o = from; i < count; i++, o += DRAW) {
      const [p, m, mat, first, instances] = [words[o], words[o + 1], words[o + 2], words[o + 3], words[o + 4]];
      if (p !== pipeline) { pass.setPipeline(pipelines[p]); pipeline = p; }
      if (mat !== material) { pass.setBindGroup(1, this.materials[mat]); material = mat; }
      const g = this.meshes[m];
      if (m !== mesh) { g.vertex.forEach((b, slot) => pass.setVertexBuffer(slot, b)); pass.setIndexBuffer(g.index, "uint32"); mesh = m; }
      // A GPU-culled set (instance count 0xFFFFFFFF): its argument record holds what the culling pass counted.
      if (instances === 0xFFFFFFFF) pass.drawIndexedIndirect(this.argsBuffer, first * 20);
      else pass.drawIndexed(g.indexCount, instances, 0, 0, first);
    }
  }

  execute(packet) {
    const words = new Uint32Array(packet.buffer, packet.byteOffset, packet.byteLength / 4);
    const [HEADER, draws, objects, joints, weightCount, shadowDraws, GLOBALS] = [words[0], words[1], words[2], words[3], words[4], words[5], words[6]];
    const [OBJECT, DRAW, SHADOW_DRAW, reflectionDraws, waters, WATER, opaqueDraws, mirrored] = [words[8], words[9], words[10], words[11], words[12], words[13], words[14], words[15]];
    const [runs, capacity, instanceCount] = [words[17], words[18], words[19]];
    const cascades = words[21], spots = words[27], pointFaces = words[23], passes = cascades + spots + pointFaces;
    this.shadowTargets(words[26], words[24], words[25], words[28], words[29]);
    this.ensureGlobals(GLOBALS * 4);
    // After the globals: one 16-word light projection per shadow pass (cascades first, then point-light faces).
    const passOffset = (HEADER + GLOBALS * (1 + mirrored)) * 4;
    const objectOffset = passOffset + passes * 64, jointOffset = objectOffset + (runs * 2 + objects * OBJECT) * 4;
    const weightOffset = jointOffset + joints * 64, instanceOffset = weightOffset + weightCount * 4;
    const drawOffset = instanceOffset + instanceCount * 4, shadowOffset = drawOffset + draws * DRAW * 4;
    const reflectionOffset = shadowOffset + (passes + shadowDraws * SHADOW_DRAW) * 4, waterOffset = reflectionOffset + reflectionDraws * DRAW * 4;
    // Local lights and cluster words come last; a section of size 0 means "unchanged, keep the previous copy".
    const [localLights, LIGHT, clusterWords] = [words[30], words[31], words[32]];
    const lightOffset = waterOffset + waters * WATER * 4, clusterOffset = lightOffset + localLights * LIGHT * 4;
    // Transmissive shadows come last, only when a pass has tint layers: per-pass entries, the table, then the tint draws.
    const [tintLayers, tintSize, tintDraws, TINT_PASS, TINT_TABLE] = [words[33], words[34], words[35], words[36], words[37]];
    const tintOffset = clusterOffset + clusterWords * 4, tintTableOffset = tintOffset + passes * TINT_PASS * 4;
    const tintDrawOffset = tintTableOffset + TINT_TABLE * 4;
    const device = this.device;
    // Header word 41 (when the header has it): the scene's shader features; without it, every feature.
    // Header word 42: features that may turn on soon, prepared in the background.
    this.sceneShaderFeatures(HEADER > 41 ? words[41] : 0xFFFFFFFF, HEADER > 42 ? words[42] : 0);
    // Header words 43 and 44: the render size (dynamic resolution); 0 means the canvas size.
    this.renderTargets(HEADER > 44 && words[43] ? words[43] : this.canvas.width, HEADER > 44 && words[44] ? words[44] : this.canvas.height);
    // Header word 45: the canvas scale C# asks for, in thousandths of the full pixel ratio (0: full); resize() applies it.
    this.canvasRequest = HEADER > 45 ? words[45] / 1000 : 0;
    // Header word 38 (when the header has it): C# asks for GPU timing this frame.
    this.timing = HEADER > 38 && words[38] && this.readbacks ? this.readbacks.find((r) => !r.busy) ?? null : null;
    if (this.timing) this.timing.kinds.length = 0;
    this.group = null;
    device.queue.writeBuffer(this.globalsBuffer, 0, packet, HEADER * 4, GLOBALS * 4);
    if (mirrored) device.queue.writeBuffer(this.reflectionGlobals, 0, packet, (HEADER + GLOBALS) * 4, GLOBALS * 4);
    // Pass matrices at 256-byte steps (dynamic uniform offset alignment); the second half holds the tint pass entries.
    if (!this.shadowPassBuffer || this.shadowPassCapacity < Math.max(1, passes)) {
      this.shadowPassBuffer?.destroy();
      this.shadowPassCapacity = Math.max(1, passes);
      this.shadowPassBuffer = device.createBuffer({ size: this.shadowPassCapacity * 512, usage: GPUBufferUsage.UNIFORM | GPUBufferUsage.COPY_DST });
      this.shadowPassGroup = device.createBindGroup({ layout: this.layout2, entries: [{ binding: 0, resource: { buffer: this.shadowPassBuffer, size: 64 } }] });
      this.tintPassGroup = device.createBindGroup({ layout: this.layout2Tint, entries: [{ binding: 0, resource: { buffer: this.shadowPassBuffer, size: 64 } },
        { binding: 1, resource: { buffer: this.shadowPassBuffer, offset: this.shadowPassCapacity * 256, size: 16 } }] });
    }
    for (let i = 0; i < passes; i++) device.queue.writeBuffer(this.shadowPassBuffer, i * 256, packet, passOffset + i * 64, 64);
    if (tintLayers) for (let i = 0; i < passes; i++)
      device.queue.writeBuffer(this.shadowPassBuffer, (this.shadowPassCapacity + i) * 256, packet, tintOffset + i * TINT_PASS * 4, 16);
    // The object buffer holds every slot; C# picks the capacity and resends all slots when it changes.
    const slotsBytes = capacity * OBJECT * 4;
    let grew = false;
    if (!this.objectBuffer || this.objectBuffer.size !== slotsBytes) {
      if (this.objectBuffer && !objects) this.needFull = true;
      this.objectBuffer?.destroy();
      this.objectBuffer = device.createBuffer({ size: slotsBytes, usage: GPUBufferUsage.STORAGE | GPUBufferUsage.COPY_DST });
      grew = true;
    }
    // Header words 46 to 51: GPU-culled instance sets (entries, argument records, the instance buffer they need, records).
    const [cullSets, CULL_SET, cullArgs, instanceCapacity, recordCapacity, recordRuns] = HEADER > 51
      ? [words[46], words[47], words[48], words[49], words[50], words[51]] : [0, 0, 0, 0, 0, 0];
    grew = grew | this.ensureStorage("jointBuffer", Math.max(1, joints) * 64) | this.ensureStorage("weightBuffer", Math.max(1, weightCount) * 4)
      | this.ensureStorage("instanceBuffer", Math.max(1, instanceCount, instanceCapacity) * 4) | this.cullBuffers(cullSets, cullArgs, recordCapacity);
    // The output pass (fog) also reads the light buffers: rebuild its bind group when they are replaced.
    const lightsGrew = this.ensureStorage("localLightBuffer", Math.max(1, localLights) * LIGHT * 4) | this.ensureStorage("clusterBuffer", Math.max(1, clusterWords) * 4);
    if (lightsGrew) { grew = true; this.outputGroup = null; }
    if (this.tintTargets(tintSize, tintLayers, TINT_TABLE)) grew = true;
    if (grew || !this.bindGroup0) {
      const entries = (globals, shadowView, pointView, spotView) => [
        { binding: 0, resource: { buffer: globals } }, { binding: 1, resource: { buffer: this.objectBuffer } },
        { binding: 2, resource: { buffer: this.jointBuffer } }, { binding: 3, resource: { buffer: this.morphBuffer } },
        { binding: 4, resource: { buffer: this.weightBuffer } }, { binding: 5, resource: shadowView }, { binding: 6, resource: this.shadowSampler },
        { binding: 7, resource: this.envCube.createView({ dimension: "cube" }) }, { binding: 8, resource: this.envSampler },
        { binding: 9, resource: this.envLut.createView() }, { binding: 10, resource: { buffer: this.instanceBuffer } },
        { binding: 11, resource: this.sceneColor.createView() }, { binding: 12, resource: pointView }, { binding: 13, resource: spotView },
        { binding: 14, resource: { buffer: this.localLightBuffer } }, { binding: 15, resource: { buffer: this.clusterBuffer } },
        { binding: 16, resource: { buffer: this.tintBuffer } }, { binding: 17, resource: { buffer: this.cullSetBuffer } },
        { binding: 18, resource: { buffer: this.recordBuffer } }];
      const shadowArray = this.shadowView(this.shadowMap);
      const pointArray = this.shadowView(this.pointShadowMap);
      const spotArray = this.shadowView(this.spotShadowMap);
      const standIn = this.shadowView(null);
      this.bindGroup0 = device.createBindGroup({ layout: this.layout0, entries: entries(this.globalsBuffer, shadowArray, pointArray, spotArray) });
      this.bindGroup0Shadow = device.createBindGroup({ layout: this.layout0, entries: entries(this.globalsBuffer, standIn, standIn, standIn) });
      this.bindGroup0Reflection = device.createBindGroup({ layout: this.layout0, entries: entries(this.reflectionGlobals, shadowArray, pointArray, spotArray) });
    }
    for (let r = 0, o = objectOffset; r < runs; r++) {
      const start = new Uint32Array(packet.buffer, packet.byteOffset + o, 2);
      device.queue.writeBuffer(this.objectBuffer, start[0] * OBJECT * 4, packet, o + 8, start[1] * OBJECT * 4);
      o += 8 + start[1] * OBJECT * 4;
    }
    if (joints) device.queue.writeBuffer(this.jointBuffer, 0, packet, jointOffset, joints * 64);
    if (weightCount) device.queue.writeBuffer(this.weightBuffer, 0, packet, weightOffset, weightCount * 4);
    if (instanceCount) device.queue.writeBuffer(this.instanceBuffer, 0, packet, instanceOffset, instanceCount * 4);
    // The GPU-culled sets follow the pass graph: entries, argument records (counts reset to 0), record upload runs.
    const tintEnd = tintLayers ? tintDrawOffset + tintDraws * SHADOW_DRAW * 4 : tintOffset;
    if (cullSets) this.writeCulling(packet, words, tintEnd + (HEADER > 40 ? words[39] * words[40] : 0) * 4, cullSets, CULL_SET, cullArgs, recordRuns);
    if (localLights) device.queue.writeBuffer(this.localLightBuffer, 0, packet, lightOffset, localLights * LIGHT * 4);
    if (clusterWords) device.queue.writeBuffer(this.clusterBuffer, 0, packet, clusterOffset, clusterWords * 4);
    // The tint table goes with every frame that has tint layers; a frame without them clears it once.
    if (tintLayers) device.queue.writeBuffer(this.tintBuffer, 0, packet, tintTableOffset, TINT_TABLE * 4);
    else if (this.tintActive) device.queue.writeBuffer(this.tintBuffer, 0, new Uint32Array(TINT_TABLE));
    this.tintActive = tintLayers > 0;

    const encoder = device.createCommandEncoder();
    // Every pass and copy of the frame, in the order of the packet's pass graph (header words 39 and 40; after the tint section).
    const graphOffset = tintLayers ? tintDrawOffset + tintDraws * SHADOW_DRAW * 4 : tintOffset;
    this.runGraph(encoder, packet, words, { graph: graphOffset / 4, passes: HEADER > 40 ? words[39] : 0, PASS: words[40],
      f32: new Float32Array(packet.buffer, packet.byteOffset, packet.byteLength / 4), draws: drawOffset / 4, shadows: shadowOffset / 4 + passes,
      reflection: reflectionOffset / 4, tint: tintDrawOffset / 4, water: waterOffset, waters, WATER, DRAW, SHADOW_DRAW, rain: words[16],
      TINT_TABLE, tintSize, tintLayers });
    this.endGroup(encoder);
    this.resolveTiming(encoder);
    const reads = this.pixelRequests ? this.copyPixels(encoder) : null;
    device.queue.submit([encoder.finish()]);
    if (reads) this.finishPixels(reads);
    this.readTiming();
    // Per-pass uniform buffers of this frame are released once the GPU is done with them.
    const used = this.frameBuffers; this.frameBuffers = [];
    if (used.length) device.queue.onSubmittedWorkDone().then(() => used.forEach((b) => b.destroy()));
    this.stats.draws = draws + shadowDraws + reflectionDraws + waters + (tintLayers ? tintDraws : 0);
    this.stats.instances = words[7];
    this.stats.frameBytes = packet.byteLength;
    this.stats.updated = objects;
  }

  // Builds the image-based lighting from C#-prepared data, running the C#-provided WGSL:
  // equirect -> base cube (mipmapped), GGX prefilter per mip and face, BRDF LUT upload.
  createEnvironment(width, height, equirect, baseSize, specularSize, roughness, samples, lutSize, lut) {
    const device = this.device;
    const usage = GPUTextureUsage.TEXTURE_BINDING | GPUTextureUsage.RENDER_ATTACHMENT | GPUTextureUsage.COPY_DST;
    const source = device.createTexture({ size: [width, height], format: HDR, usage });
    device.queue.writeTexture({ texture: source }, bytes(equirect), { bytesPerRow: width * 8 }, [width, height]);
    const baseLevels = Math.floor(Math.log2(baseSize)) + 1;
    const base = device.createTexture({ size: [baseSize, baseSize, 6], format: HDR, mipLevelCount: baseLevels, usage });
    const specular = device.createTexture({ size: [specularSize, specularSize, 6], format: HDR, mipLevelCount: roughness.length, usage });
    const sampler = device.createSampler({ magFilter: "linear", minFilter: "linear", mipmapFilter: "linear", addressModeU: "repeat", addressModeV: "clamp-to-edge" });
    const pipeline = (code, name) => { const module = device.createShaderModule({ code }); this.watchShader(module, name);
      return device.createRenderPipeline({ layout: "auto", vertex: { module, entryPoint: "vs" }, fragment: { module, entryPoint: "fs", targets: [{ format: HDR }] } }); };
    // Compiled once per executor: a procedural sky (C27) builds its environment again as the sun moves.
    const { equirectPipeline, prefilterPipeline } = this.environmentPipelines ??= {
      equirectPipeline: pipeline(this.options.shaders.equirect, "equirect"), prefilterPipeline: pipeline(this.options.shaders.prefilter, "prefilter") };
    const faceView = (texture, level, face) => texture.createView({ dimension: "2d", baseMipLevel: level, mipLevelCount: 1, baseArrayLayer: face, arrayLayerCount: 1 });
    const buffers = [];
    const run = (encoder, pipe, target, params, sourceView) => {
      const uniform = device.createBuffer({ size: 16, usage: GPUBufferUsage.UNIFORM | GPUBufferUsage.COPY_DST });
      device.queue.writeBuffer(uniform, 0, new Float32Array(params));
      buffers.push(uniform);
      const group = device.createBindGroup({ layout: pipe.getBindGroupLayout(0), entries: [
        { binding: 0, resource: { buffer: uniform } }, { binding: 1, resource: sourceView }, { binding: 2, resource: sampler }] });
      const pass = encoder.beginRenderPass({ colorAttachments: [{ view: target, loadOp: "clear", storeOp: "store" }] });
      pass.setPipeline(pipe); pass.setBindGroup(0, group); pass.draw(3); pass.end();
    };
    let encoder = device.createCommandEncoder();
    for (let face = 0; face < 6; face++) run(encoder, equirectPipeline, faceView(base, 0, face), [face, 0, baseSize, 0], source.createView());
    device.queue.submit([encoder.finish()]);
    this.mipmaps(base, HDR, baseLevels, 6);
    encoder = device.createCommandEncoder();
    const baseCube = base.createView({ dimension: "cube" });
    roughness.forEach((r, level) => { for (let face = 0; face < 6; face++) run(encoder, prefilterPipeline, faceView(specular, level, face), [face, r, baseSize, samples], baseCube); });
    device.queue.submit([encoder.finish()]);
    const lutTexture = device.createTexture({ size: [lutSize, lutSize], format: HDR, usage: GPUTextureUsage.TEXTURE_BINDING | GPUTextureUsage.COPY_DST });
    device.queue.writeTexture({ texture: lutTexture }, bytes(lut), { bytesPerRow: lutSize * 8 }, [lutSize, lutSize]);
    device.queue.onSubmittedWorkDone().then(() => { source.destroy(); base.destroy(); buffers.forEach((b) => b.destroy()); });
    this.envCube.destroy(); this.envLut.destroy();
    this.envCube = specular; this.envLut = lutTexture;
    this.bindGroup0 = null; this.outputGroup = null;
  }

  clearEnvironment() {
    this.envCube.destroy(); this.envLut.destroy();
    this.envCube = this.device.createTexture({ size: [1, 1, 6], format: HDR, usage: GPUTextureUsage.TEXTURE_BINDING });
    this.envLut = this.device.createTexture({ size: [1, 1], format: HDR, usage: GPUTextureUsage.TEXTURE_BINDING });
    this.bindGroup0 = null; this.outputGroup = null;
  }

  clear() {
    this.generation = (this.generation ?? 0) + 1;
    for (const m of this.meshes) { m?.vertex.forEach((b) => b.destroy()); m?.index.destroy(); }
    for (const t of this.textures) t?.texture?.destroy();
    for (const b of this.materialBuffers ?? []) b?.destroy();
    this.textures = []; this.materials = []; this.meshes = []; this.pipelineArgs = []; this.materialBuffers = []; this.materialBindings = [];
    // Every variant goes with the pipelines: the next packet compiles the new scene's pipelines as the first one did.
    this.pipelines = []; this.variants = new Map(); this.sceneFeatures = null; this.activeFeatures = null; this.warmFeatures = null;
  }

  // Resources the live scene no longer references (C# decides; ids are never reused). Work already submitted keeps
  // them alive until it completes.
  release(meshes, materials, textures) {
    for (const id of meshes) { const m = this.meshes[id]; if (!m) continue; m.vertex.forEach((b) => b.destroy()); m.index.destroy(); this.meshes[id] = null; }
    for (const id of materials) { this.materialBuffers?.[id]?.destroy(); if (this.materialBuffers) this.materialBuffers[id] = null; if (this.materialBindings) this.materialBindings[id] = null; this.materials[id] = null; }
    for (const id of textures) { this.textures[id]?.texture?.destroy(); this.textures[id] = null; }
    this.stats.released = (this.stats.released ?? 0) + meshes.length + materials.length + textures.length;
  }

  // The last frames read back as (kind, nanoseconds) pairs, for C# to average; null when the device has no timestamp queries.
  getTimings() { return this.querySet ? (this.timingFrames ?? []).flat() : null; }

  getStats() { return { adapter: this.adapter, draws: this.stats.draws, fps: this.stats.fps, frameBytes: this.stats.frameBytes, instances: this.stats.instances ?? 0,
    csharpMs: this.stats.csharpMs ?? 0, encodeMs: this.stats.encodeMs ?? 0, updatedObjects: this.stats.updated ?? 0,
    resident: [this.meshes, this.materials, this.textures].reduce((n, list) => n + list.filter(Boolean).length, 0), released: this.stats.released ?? 0,
    pixelRatio: this.stats.pixelRatio ?? 0 }; }

  // After a lost device: stop drawing and listening; the GPU objects went with the device.
  abandon() { this.disposed = true; cancelAnimationFrame(this.frameRequest); this.listening?.abort(); }

  // Test hook (window.__sufficitGraphicsWebGpu.loseDevice()): destroys the device as a driver reset would lose it, so the
  // recovery path of C# (WebGpuRenderer recovery) can be exercised in a headless browser.
  loseDevice() { this.device.destroy(); }

  dispose() { this.pixelRequests?.forEach((r) => r.reject(new Error("The renderer was disposed."))); this.pixelRequests = null; this.listening?.abort(); this.disposed = true; cancelAnimationFrame(this.frameRequest); this.clear(); this.device.destroy(); }
}

// Creates a device and an executor on the canvas (at start-up, and again by recover() after a lost device).
async function start(canvas, options, callbacks) {
  if (!navigator.gpu) throw new Error("WebGPU is not available in this browser.");
  const adapter = await navigator.gpu.requestAdapter({ powerPreference: "high-performance" });
  if (!adapter) throw new Error("No WebGPU adapter.");
  // Compressed texture formats are optional features: ask for the ones C# listed that this adapter has.
  const wanted = [...new Set((options.compressedTextures ?? []).map((f) => f.feature))].filter((f) => adapter.features.has(f));
  // Optional features C# decided to use (half precision: shader-f16), when the adapter has them.
  for (const feature of options.features ?? []) if (adapter.features.has(feature) && !wanted.includes(feature)) wanted.push(feature);
  // GPU timing is optional too: asked for only when C# wants it and the adapter has it.
  if (options.gpuTiming && adapter.features.has("timestamp-query")) wanted.push("timestamp-query");
  const device = await adapter.requestDevice({ requiredFeatures: wanted });
  const context = canvas.getContext("webgpu");
  const format = navigator.gpu.getPreferredCanvasFormat();
  context.configure({ device, format, alphaMode: "opaque" });
  const executor = new Executor(device, adapter.info, canvas, context, format, options, callbacks);
  // The device's current executor: reloadShaders() replaces it on the same device, and the handlers follow.
  device.sgExecutor = executor;
  // Errors and device loss arrive as events after this synchronous setup, so nothing is missed. A device destroyed by
  // dispose() is not a failure; any other loss is reported, and C# decides whether to recover (WebGpuRenderer).
  device.lost.then((info) => {
    const current = device.sgExecutor;
    if (current.disposed) return;
    console.error("WebGPU device lost:", info.message);
    current.report("device-lost", info.message, String(info.reason ?? "unknown"));
  });
  device.addEventListener("uncapturederror", (event) => {
    const error = event.error;
    const kind = typeof GPUOutOfMemoryError !== "undefined" && error instanceof GPUOutOfMemoryError ? "out-of-memory"
      : typeof GPUInternalError !== "undefined" && error instanceof GPUInternalError ? "internal" : "validation";
    console.error(`WebGPU ${kind} error:`, error?.message);
    device.sgExecutor.report(kind, error?.message);
  });
  // Keep the adapter reachable: when it is garbage collected the WebGPU instance can go away and the device is lost.
  executor.gpuAdapter = adapter;
  globalThis.__sufficitGraphicsWebGpu = executor; // diagnostics hook
  return executor;
}

export async function create(canvas, options, callbacks) {
  let executor = await start(canvas, options, callbacks);
  // Synchronous frame exports exist only when .NET runs in this page (WebAssembly); otherwise every frame is asynchronous.
  try {
    const runtime = globalThis.getDotnetRuntime?.(0);
    const exported = runtime && await runtime.getAssemblyExports(options.assembly);
    executor.frames = options.exports.split(".").reduce((scope, name) => scope?.[name], exported) ?? null;
  } catch (e) { console.warn("Sufficit.Graphics: synchronous frames are unavailable, using asynchronous interop.", e); executor.frames = null; executor.report("sync-frames", e?.message ?? e); }
  // Size reported by a host without layout (a worker); kept for the executors that replace this one.
  let hostSize = null, annotationTarget = null;
  // Thin wrapper so C# can call methods by name through IJSObjectReference; it always targets the current executor.
  const api = {
    // Host input and size for an OffscreenCanvas (CSS pixels relative to the canvas; see Executor.pointerDown).
    resize: (width, height, ratio = 1) => { hostSize = { width, height, ratio }; executor.hostSize = hostSize; },
    // Where a host without a page posts the annotation placements (postAnnotations); kept like the size.
    annotationTarget: (target) => { annotationTarget = target ?? null; executor.annotationTarget = annotationTarget; },
    pointerDown: (x, y, button = 0) => executor.pointerDown(x, y, button),
    pointerMove: (x, y) => executor.pointerMove(x, y),
    pointerUp: (x, y, width, height) => executor.pointerUp(x, y, width, height),
    pointerCancel: () => executor.pointerCancel(),
    wheel: (delta) => executor.wheel(delta),
    createTexture: (...a) => executor.createTexture(...a),
    updateTexture: (...a) => executor.updateTexture(...a),
    readPixels: (...a) => executor.readPixels(...a),
    createMaterial: (...a) => executor.createMaterial(...a),
    updateMaterial: (...a) => executor.updateMaterial(...a),
    createMesh: (...a) => executor.createMesh(...a),
    createPipeline: (...a) => executor.createPipeline(...a),
    createMorph: (...a) => executor.createMorph(...a),
    createEnvironment: (...a) => executor.createEnvironment(...a),
    clearEnvironment: () => executor.clearEnvironment(),
    clear: () => executor.clear(),
    release: (...a) => executor.release(...a),
    stats: () => executor.getStats(),
    // The device limit C# checks textures against (TextureSizeLimit).
    maxTextureDimension: () => executor.device.limits.maxTextureDimension2D,
    timings: () => executor.getTimings(),
    // After a lost device C# asks for a new device and executor on the same canvas, then uploads everything again.
    recover: async () => {
      const previous = executor;
      previous.abandon();
      executor = await start(canvas, options, callbacks);
      executor.frames = previous.frames;
      Object.assign(executor, { hostSize, annotationTarget, lastRenderScale: previous.lastRenderScale });
      // Pending readbacks move to the new executor (a new context configuration, so the canvas is made readable again).
      if (previous.pixelRequests) { executor.pixelRequests = previous.pixelRequests; if (executor.pixelRequests.some((r) => !r.linear)) executor.readableCanvas(); }
    },
    // WGSL hot reload (development): a new executor on the same device compiles the given modules; C# uploads everything
    // again on the next frame, as after recover().
    reloadShaders: (shaders) => {
      const previous = executor;
      previous.abandon();
      previous.clear();
      options.shaders = shaders;
      executor = new Executor(previous.device, previous.adapterInfo, canvas, previous.context, previous.format, options, callbacks);
      Object.assign(executor, { frames: previous.frames, gpuAdapter: previous.gpuAdapter, hostSize, annotationTarget, lastRenderScale: previous.lastRenderScale,
        pixelRequests: previous.pixelRequests, canvasReadable: previous.canvasReadable });
      previous.device.sgExecutor = executor;
      globalThis.__sufficitGraphicsWebGpu = executor;
    },
    dispose: () => executor.dispose(),
  };
  return api;
}
