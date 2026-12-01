// Purpose: GPU culling of large instance sets for the Sufficit.Graphics executor (C29). C# decides which instances are
//          culled on the GPU, the sets, their regions of the instance list and their indirect argument records, and owns
//          the WGSL (the "cull" module); this module only sizes the buffers, writes the packet's sections and runs the
//          compute pass, one dispatch per set.
// Usage: imported by sufficit-graphics-webgpu.js (initCulling, cullBuffers, writeCulling, cullPass).
// Last modified: 2026-12-01

const SET_BYTES = 128, UNIFORM_STEP = 256, ARGS_BYTES = 20, RECORD_BYTES = 48, WORKGROUP = 64;

export function initCulling(x) {
  const device = x.device, storage = GPUBufferUsage.STORAGE | GPUBufferUsage.COPY_DST;
  // Bound by the scene group (bindings 17 and 18) whether or not the scene has sets.
  x.cullSetBuffer = device.createBuffer({ size: SET_BYTES, usage: storage });
  x.recordBuffer = device.createBuffer({ size: RECORD_BYTES, usage: storage });
  x.argsBuffer = device.createBuffer({ size: ARGS_BYTES, usage: GPUBufferUsage.INDIRECT | storage });
  x.cullUniform = null; x.cullCapacity = 0; x.recordCapacity = 0; x.cullCounts = new Uint32Array(0);
  x.cullPipeline = null; x.cullGroup = null; x.cullGroupKey = null;
}

const pow2 = (n) => Math.max(256, 1 << Math.ceil(Math.log2(Math.max(1, n))));

// Sizes the buffers from header words 46 to 50. Returns true when a buffer of the scene bind group was replaced. The record
// buffer holds what C# uploaded over many frames: a new one is empty, so the executor asks C# to send everything again.
export function cullBuffers(x, sets, args, records) {
  const device = x.device, storage = GPUBufferUsage.STORAGE | GPUBufferUsage.COPY_DST;
  let grew = false;
  if (x.cullSetBuffer.size < sets * SET_BYTES) {
    x.cullSetBuffer.destroy();
    x.cullSetBuffer = device.createBuffer({ size: pow2(sets * SET_BYTES), usage: storage });
    grew = true;
  }
  if (records * RECORD_BYTES > x.recordBuffer.size || (records === 0 && x.recordCapacity > 0)) {
    if (x.recordCapacity > 0 && records > 0) x.needFull = true;
    x.recordBuffer.destroy();
    x.recordBuffer = device.createBuffer({ size: Math.max(RECORD_BYTES, records * RECORD_BYTES), usage: storage });
    grew = true;
  }
  x.recordCapacity = records;
  if (x.argsBuffer.size < args * ARGS_BYTES) {
    x.argsBuffer.destroy();
    x.argsBuffer = device.createBuffer({ size: pow2(args * ARGS_BYTES), usage: GPUBufferUsage.INDIRECT | storage });
  }
  if (x.cullCapacity < sets) {
    x.cullUniform?.destroy();
    x.cullCapacity = Math.max(sets, x.cullCapacity * 2);
    x.cullUniform = device.createBuffer({ size: x.cullCapacity * UNIFORM_STEP, usage: GPUBufferUsage.UNIFORM | GPUBufferUsage.COPY_DST });
  }
  return grew;
}

// The sections after the pass graph: set entries (storage for the vertex stage, and one uniform slot per set for the
// compute pass), argument records (instance counts 0, so the pass counts from scratch) and record upload runs.
export function writeCulling(x, packet, words, offset, sets, SET, args, runs) {
  const queue = x.device.queue;
  queue.writeBuffer(x.cullSetBuffer, 0, packet, offset, sets * SET * 4);
  if (x.cullCounts.length < sets) x.cullCounts = new Uint32Array(sets);
  for (let i = 0; i < sets; i++) {
    queue.writeBuffer(x.cullUniform, i * UNIFORM_STEP, packet, offset + i * SET * 4, SET * 4);
    x.cullCounts[i] = words[offset / 4 + i * SET + 1];
  }
  let o = offset + sets * SET * 4;
  queue.writeBuffer(x.argsBuffer, 0, packet, o, args * ARGS_BYTES);
  o += args * ARGS_BYTES;
  for (let r = 0; r < runs; r++) {
    const first = words[o / 4], count = words[o / 4 + 1];
    queue.writeBuffer(x.recordBuffer, first * RECORD_BYTES, packet, o + 8, count * RECORD_BYTES);
    o += 8 + count * RECORD_BYTES;
  }
}

function pipeline(x) {
  if (x.cullPipeline) return x.cullPipeline;
  const device = x.device, compute = GPUShaderStage.COMPUTE;
  const module = device.createShaderModule({ code: x.options.shaders.cull });
  x.watchShader(module, "cull");
  x.cullLayout = device.createBindGroupLayout({ entries: [
    { binding: 0, visibility: compute, buffer: { type: "uniform" } },
    { binding: 1, visibility: compute, buffer: { type: "uniform", hasDynamicOffset: true, minBindingSize: SET_BYTES } },
    { binding: 2, visibility: compute, buffer: { type: "read-only-storage" } },
    { binding: 3, visibility: compute, buffer: { type: "storage" } },
    { binding: 4, visibility: compute, buffer: { type: "storage" } }] });
  x.cullPipeline = device.createComputePipeline({ layout: device.createPipelineLayout({ bindGroupLayouts: [x.cullLayout] }),
    compute: { module, entryPoint: "cull" } });
  return x.cullPipeline;
}

// The culling compute pass (pass graph operation 6): one dispatch per set over its uploaded instances.
export function cullPass(x, encoder, kind, sets) {
  const compute = pipeline(x);
  const key = [x.globalsBuffer, x.cullUniform, x.recordBuffer, x.instanceBuffer, x.argsBuffer];
  if (!x.cullGroup || x.cullGroupKey.some((buffer, i) => buffer !== key[i])) {
    x.cullGroup = x.device.createBindGroup({ layout: x.cullLayout, entries: [
      { binding: 0, resource: { buffer: x.globalsBuffer } }, { binding: 1, resource: { buffer: x.cullUniform, size: SET_BYTES } },
      { binding: 2, resource: { buffer: x.recordBuffer } }, { binding: 3, resource: { buffer: x.instanceBuffer } },
      { binding: 4, resource: { buffer: x.argsBuffer } }] });
    x.cullGroupKey = key;
  }
  const pass = x.beginPass(encoder, kind, {}, true);
  pass.setPipeline(compute);
  for (let i = 0; i < sets; i++) {
    const count = x.cullCounts[i];
    if (!count) continue;
    pass.setBindGroup(0, x.cullGroup, [i * UNIFORM_STEP]);
    pass.dispatchWorkgroups(Math.ceil(count / WORKGROUP));
  }
  pass.end();
}
