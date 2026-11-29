// Purpose: water and planar-reflection resources for the Sufficit.Graphics WebGPU executor (C# decides; this only builds GPU objects).
// Usage: imported by sufficit-graphics-webgpu.js.
// Last modified: 2026-11-29

const HDR = "rgba16float";

export function initWater(x, options) {
  const device = x.device;
  x.waterLayout = device.createBindGroupLayout({ entries: [
    { binding: 0, visibility: GPUShaderStage.VERTEX | GPUShaderStage.FRAGMENT, buffer: { type: "uniform" } },
    { binding: 1, visibility: GPUShaderStage.FRAGMENT, texture: {} },
    { binding: 2, visibility: GPUShaderStage.FRAGMENT, texture: { sampleType: "depth", multisampled: x.samples > 1 } },
    { binding: 3, visibility: GPUShaderStage.FRAGMENT, texture: {} },
    { binding: 4, visibility: GPUShaderStage.FRAGMENT, sampler: {} }] });
  const module = device.createShaderModule({ code: options.shaders.water });
  module.getCompilationInfo().then((info) => info.messages.forEach((m) => console[m.type === "error" ? "error" : "warn"](`WGSL water ${m.type} ${m.lineNum}:${m.linePos} ${m.message}`)));
  x.waterPipeline = device.createRenderPipeline({
    layout: device.createPipelineLayout({ bindGroupLayouts: [x.layout0, x.waterLayout] }),
    vertex: { module, entryPoint: "vsWater", buffers: x.vertexLayout() },
    fragment: { module, entryPoint: "fsWater", targets: [{ format: HDR }] },
    primitive: { topology: "triangle-list", cullMode: "none" },
    depthStencil: { format: x.depthState.format, depthWriteEnabled: false, depthCompare: x.depthState.compare },
    multisample: { count: x.samples } });
  x.waterSampler = device.createSampler({ magFilter: "linear", minFilter: "linear", addressModeU: "clamp-to-edge", addressModeV: "clamp-to-edge" });
  x.waterBuffers = [];
  x.reflectionGlobals = device.createBuffer({ size: 4096, usage: GPUBufferUsage.UNIFORM | GPUBufferUsage.COPY_DST });
  x.reflectionPipelines = [];
  const rain = device.createShaderModule({ code: options.shaders.rain });
  rain.getCompilationInfo().then((info) => info.messages.forEach((m) => console[m.type === "error" ? "error" : "warn"](`WGSL rain ${m.type} ${m.lineNum}:${m.linePos} ${m.message}`)));
  x.rainPipeline = device.createRenderPipeline({
    layout: device.createPipelineLayout({ bindGroupLayouts: [x.layout0] }),
    vertex: { module: rain, entryPoint: "vsRain" },
    fragment: { module: rain, entryPoint: "fsRain", targets: [{ format: HDR,
      blend: { color: { srcFactor: "src-alpha", dstFactor: "one-minus-src-alpha" }, alpha: { srcFactor: "one", dstFactor: "one-minus-src-alpha" } } }] },
    primitive: { topology: "triangle-list", cullMode: "none" },
    depthStencil: { format: x.depthState.format, depthWriteEnabled: false, depthCompare: x.depthState.compare },
    multisample: { count: x.samples } });
}

// Rain streaks: drops are generated in the vertex shader; only the count comes from C#.
export function drawRain(x, pass, drops) {
  if (!drops) return;
  pass.setPipeline(x.rainPipeline);
  pass.setBindGroup(0, x.bindGroup0);
  pass.draw(6, drops);
}

// Same pipeline as the main pass, but for the mirror: reflected geometry flips the winding, and the target is single-sampled.
export function createReflectionPipeline(x, id, blend, cull, topology) {
  x.reflectionPipelines[id] = x.device.createRenderPipeline({
    layout: x.pipelineLayout,
    vertex: { module: x.module, entryPoint: "vs", buffers: x.vertexLayout() },
    fragment: { module: x.module, entryPoint: "fs", targets: [{ format: HDR }] },
    primitive: { topology, cullMode: cull && topology === "triangle-list" ? "back" : "none", frontFace: "cw",
      stripIndexFormat: topology === "line-strip" ? "uint32" : undefined },
    depthStencil: { format: x.depthState.format, depthWriteEnabled: !blend, depthCompare: x.depthState.compare } });
}

export function resizeWater(x, w, h) {
  x.sceneColor?.destroy(); x.reflection?.destroy(); x.reflectionDepth?.destroy();
  const device = x.device;
  // Full mip chain: rough transmissive materials read a blurrier level of the opaque scene (see sceneMips).
  const levels = Math.floor(Math.log2(Math.max(w, h))) + 1;
  x.sceneColor = device.createTexture({ size: [w, h], format: HDR, mipLevelCount: levels,
    usage: GPUTextureUsage.TEXTURE_BINDING | GPUTextureUsage.COPY_DST | GPUTextureUsage.RENDER_ATTACHMENT });
  x.sceneMipPasses = null;
  const rw = Math.max(1, Math.ceil(w / 2)), rh = Math.max(1, Math.ceil(h / 2));
  x.reflection = device.createTexture({ size: [rw, rh], format: HDR, usage: GPUTextureUsage.RENDER_ATTACHMENT | GPUTextureUsage.TEXTURE_BINDING });
  x.reflectionDepth = device.createTexture({ size: [rw, rh], format: x.depthState.format, usage: GPUTextureUsage.RENDER_ATTACHMENT });
}

// Downsamples the copied opaque scene into its mip chain inside the frame's encoder (views and groups cached per size).
export function sceneMips(x, encoder) {
  const device = x.device, texture = x.sceneColor;
  if (!x.sceneMipPasses) {
    const pipeline = (x.mipPipelines ??= {})[HDR] ??= device.createRenderPipeline({ layout: "auto",
      vertex: { module: x.mipModule, entryPoint: "vs" }, fragment: { module: x.mipModule, entryPoint: "fs", targets: [{ format: HDR }] } });
    const sampler = x.mipSampler ??= device.createSampler({ minFilter: "linear", magFilter: "linear" });
    const view = (level) => texture.createView({ baseMipLevel: level, mipLevelCount: 1 });
    x.sceneMipPasses = [];
    for (let level = 1; level < texture.mipLevelCount; level++)
      x.sceneMipPasses.push({ pipeline, target: view(level), group: device.createBindGroup({ layout: pipeline.getBindGroupLayout(0),
        entries: [{ binding: 0, resource: view(level - 1) }, { binding: 1, resource: sampler }] }) });
  }
  for (const step of x.sceneMipPasses) {
    const pass = encoder.beginRenderPass({ colorAttachments: [{ view: step.target, loadOp: "clear", storeOp: "store" }] });
    pass.setPipeline(step.pipeline); pass.setBindGroup(0, step.group); pass.draw(3); pass.end();
  }
}

export function reflectionPass(x, encoder, words, from, count, DRAW) {
  const pass = encoder.beginRenderPass({
    colorAttachments: [{ view: x.reflection.createView(), clearValue: { r: 0, g: 0, b: 0, a: 0 }, loadOp: "clear", storeOp: "store" }],
    depthStencilAttachment: { view: x.reflectionDepth.createView(), depthClearValue: x.depthState.clear, depthLoadOp: "clear", depthStoreOp: "discard" } });
  pass.setBindGroup(0, x.bindGroup0Reflection);
  x.drawList(pass, words, from, count, DRAW, x.reflectionPipelines);
  pass.end();
}

export function drawWater(x, pass, packet, words, offset, waters, blockWords) {
  const device = x.device;
  pass.setPipeline(x.waterPipeline);
  pass.setBindGroup(0, x.bindGroup0);
  for (let i = 0; i < waters; i++) {
    const start = offset + i * blockWords * 4;
    x.waterBuffers[i] ??= device.createBuffer({ size: blockWords * 4, usage: GPUBufferUsage.UNIFORM | GPUBufferUsage.COPY_DST });
    device.queue.writeBuffer(x.waterBuffers[i], 0, packet, start, blockWords * 4);
    const group = device.createBindGroup({ layout: x.waterLayout, entries: [
      { binding: 0, resource: { buffer: x.waterBuffers[i] } }, { binding: 1, resource: x.sceneColor.createView() },
      { binding: 2, resource: x.depth.createView() }, { binding: 3, resource: x.reflection.createView() }, { binding: 4, resource: x.waterSampler }] });
    const mesh = x.meshes[words[start / 4]];
    pass.setBindGroup(1, group);
    mesh.vertex.forEach((b, slot) => pass.setVertexBuffer(slot, b));
    pass.setIndexBuffer(mesh.index, "uint32");
    pass.drawIndexed(mesh.indexCount, 1, 0, 0, words[start / 4 + 1]);
  }
}

// Bloom: the executor only chains the passes; C# owns the shaders, intensity and threshold (globals) and the mip count.
export function initBloom(x, options) {
  const device = x.device;
  const module = device.createShaderModule({ code: options.shaders.bloom });
  module.getCompilationInfo().then((info) => info.messages.forEach((m) => console[m.type === "error" ? "error" : "warn"](`WGSL bloom ${m.type} ${m.lineNum}:${m.linePos} ${m.message}`)));
  const pipeline = (entryPoint, additive) => device.createRenderPipeline({ layout: "auto",
    vertex: { module, entryPoint: "vsBloom" },
    fragment: { module, entryPoint, targets: [{ format: HDR, blend: additive
      ? { color: { srcFactor: "one", dstFactor: "one" }, alpha: { srcFactor: "one", dstFactor: "one" } } : undefined }] } });
  x.bloomDown = pipeline("fsBloomDown", false);
  x.bloomUp = pipeline("fsBloomUp", true);
  x.bloomSampler = device.createSampler({ magFilter: "linear", minFilter: "linear", addressModeU: "clamp-to-edge", addressModeV: "clamp-to-edge" });
  x.bloomEmpty = device.createTexture({ size: [1, 1], format: HDR, usage: GPUTextureUsage.TEXTURE_BINDING });
}

export function resizeBloom(x, w, h) {
  x.bloom?.destroy();
  // Six levels, fewer when the half-resolution target is too small for them (a canvas under 64 pixels).
  const [bw, bh] = [Math.max(1, w >> 1), Math.max(1, h >> 1)];
  x.bloom = x.device.createTexture({ size: [bw, bh], format: HDR, mipLevelCount: Math.min(6, Math.floor(Math.log2(Math.max(bw, bh))) + 1),
    usage: GPUTextureUsage.RENDER_ATTACHMENT | GPUTextureUsage.TEXTURE_BINDING });
}

export function bloomPasses(x, encoder, mips) {
  if (!mips) return;
  const device = x.device;
  const levels = Math.min(mips, x.bloom.mipLevelCount);
  const level = (i) => x.bloom.createView({ baseMipLevel: i, mipLevelCount: 1 });
  const run = (pipe, source, sourceWidth, sourceHeight, target, first, load) => {
    const params = device.createBuffer({ size: 16, usage: GPUBufferUsage.UNIFORM | GPUBufferUsage.COPY_DST });
    device.queue.writeBuffer(params, 0, new Float32Array([1 / sourceWidth, 1 / sourceHeight, first ? 1 : 0, 0]));
    const pass = encoder.beginRenderPass({ colorAttachments: [{ view: target, loadOp: load ? "load" : "clear", storeOp: "store" }] });
    pass.setPipeline(pipe);
    pass.setBindGroup(0, device.createBindGroup({ layout: pipe.getBindGroupLayout(0), entries: [{ binding: 0, resource: { buffer: x.globalsBuffer } }] }));
    pass.setBindGroup(1, device.createBindGroup({ layout: pipe.getBindGroupLayout(1), entries: [
      { binding: 0, resource: source }, { binding: 1, resource: x.bloomSampler }, { binding: 2, resource: { buffer: params } }] }));
    pass.draw(3);
    pass.end();
    x.frameBuffers.push(params);
  };
  const size = (i) => [Math.max(1, x.bloom.width >> i), Math.max(1, x.bloom.height >> i)];
  run(x.bloomDown, x.hdr.createView(), x.hdr.width, x.hdr.height, level(0), true, false);
  for (let i = 1; i < levels; i++) run(x.bloomDown, level(i - 1), ...size(i - 1), level(i), false, false);
  for (let i = levels - 1; i > 0; i--) run(x.bloomUp, level(i), ...size(i), level(i - 1), false, true);
}
