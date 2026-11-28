// Purpose: water and planar-reflection resources for the Sufficit.Graphics WebGPU executor (C# decides; this only builds GPU objects).
// Usage: imported by sufficit-graphics-webgpu.js.
// Last modified: 2026-11-28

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
    depthStencil: { format: "depth24plus", depthWriteEnabled: false, depthCompare: "less" },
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
    depthStencil: { format: "depth24plus", depthWriteEnabled: false, depthCompare: "less" },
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
    depthStencil: { format: "depth24plus", depthWriteEnabled: !blend, depthCompare: "less" } });
}

export function resizeWater(x, w, h) {
  x.sceneColor?.destroy(); x.reflection?.destroy(); x.reflectionDepth?.destroy();
  const device = x.device;
  x.sceneColor = device.createTexture({ size: [w, h], format: HDR, usage: GPUTextureUsage.TEXTURE_BINDING | GPUTextureUsage.COPY_DST });
  const rw = Math.max(1, Math.ceil(w / 2)), rh = Math.max(1, Math.ceil(h / 2));
  x.reflection = device.createTexture({ size: [rw, rh], format: HDR, usage: GPUTextureUsage.RENDER_ATTACHMENT | GPUTextureUsage.TEXTURE_BINDING });
  x.reflectionDepth = device.createTexture({ size: [rw, rh], format: "depth24plus", usage: GPUTextureUsage.RENDER_ATTACHMENT });
}

export function reflectionPass(x, encoder, words, from, count, DRAW) {
  const pass = encoder.beginRenderPass({
    colorAttachments: [{ view: x.reflection.createView(), clearValue: { r: 0, g: 0, b: 0, a: 0 }, loadOp: "clear", storeOp: "store" }],
    depthStencilAttachment: { view: x.reflectionDepth.createView(), depthClearValue: 1, depthLoadOp: "clear", depthStoreOp: "discard" } });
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
