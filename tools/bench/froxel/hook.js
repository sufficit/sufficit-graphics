// Purpose: run a generated fog benchmark in the live browser or worker executor.
// Usage: evaluate the generated script, then await installFogGrid(globalThis.__sufficitGraphicsWebGpu).
// Last modified: 2026-12-03
globalThis.installFogGrid = async function installFogGrid(executor, options = {}) {
  const { densityMultiplier = 1, tile = 8, slices = 64, far = 150, shadowStudy = false, hybridStudy = false, gridSubsteps = 1, radialBand } = options;
  if (![1, 4, 8, 16].includes(gridSubsteps)) throw new Error("Expected 1, 4, 8 or 16 radial samples per grid slice.");
  if (!Number.isInteger(tile) || tile < 1 || !Number.isInteger(slices) || slices < 1 ||
      !Number.isFinite(far) || far <= 0 || !Number.isFinite(densityMultiplier) || densityMultiplier <= 0) {
    throw new Error("Expected positive fog grid dimensions, range and density multiplier.");
  }

  if (radialBand !== undefined && (!Array.isArray(radialBand) || radialBand.length !== 2 ||
      !radialBand.every(Number.isFinite) || !(0 < radialBand[0] && radialBand[0] < radialBand[1] && radialBand[1] < far))) {
    throw new Error("Expected radialBand to contain two increasing distances between zero and far.");
  }

  const device = executor.device;
  const originalOutput = executor.outputPass;
  const sources = globalThis.fogGridSources[executor.samples];
  const modes = new Map();

  async function build(name, code) {
    const module = device.createShaderModule({ code, label: "fog probe " + name });
    const errors = (await module.getCompilationInfo()).messages.filter(message => message.type === "error");
    if (errors.length) throw new Error(name + ": " + errors.map(message => message.lineNum + ": " + message.message).join("\n"));

    await buildMode(name);
    if (name === "grid" && hybridStudy) {
      await buildMode("hybrid");
      await buildMode("hybrid-mask");
      await buildMode("hybrid-guard");
      await buildMode("hybrid-guard-mask");
    }
    if (shadowStudy) {
      await buildMode(name + "-unshadowed", false);
      await buildMode(name + "-nobeam", true, 0);
    }

    async function buildMode(modeName, fogLocalShadows = true, fogLocalIntensity = 1) {
      const constants = { densityMultiplier, fogLocalIntensity, fogLocalShadows: Number(fogLocalShadows) };
      if (name === "grid") {
        constants.gridFar = far;
        if (radialBand) [constants.gridBandNear, constants.gridBandFar] = radialBand;
      }
      const fragmentConstants = name === "grid" ? {
        ...constants, hybridSpots: Number(modeName.startsWith("hybrid")),
        hybridGuard: Number(modeName.startsWith("hybrid-guard")), hybridMask: Number(modeName.endsWith("-mask"))
      } : constants;
      const createOutput = scaled => device.createRenderPipelineAsync({
        layout: "auto",
        vertex: { module, entryPoint: scaled ? "vsOutputScaled" : "vsOutput" },
        fragment: { module, entryPoint: scaled ? "fsOutputScaled" : "fsOutput", constants: fragmentConstants, targets: [{ format: executor.format }] }
      });
      const [normal, scaled] = await Promise.all([createOutput(false), createOutput(true)]);
      const compute = name === "grid" ? await device.createComputePipelineAsync({
        layout: "auto", compute: { module, entryPoint: "buildVolume", constants: { ...constants, gridSubsteps } }
      }) : null;
      modes.set(modeName, { normal, scaled, compute });
    }
  }

  await Promise.all(Object.entries(sources).filter(([name]) => shadowStudy || name !== "256").map(([name, code]) => build(name, code)));
  let current = "32", volume = null, volumeView = null, cached = null;
  function bind(pipeline, index, bindings) {
    const entries = bindings.map(([binding, resource]) => ({ binding, resource }));
    return device.createBindGroup({ layout: pipeline.getBindGroupLayout(index), entries });
  }

  executor.outputPass = function outputPass(encoder, hdrView) {
    const width = executor.hdr.width, height = executor.hdr.height;
    const mode = modes.get(current);
    const grid = mode.compute !== null;
    const scaled = width !== executor.canvas.width || height !== executor.canvas.height;
    const pipeline = scaled ? mode.scaled : mode.normal;
    const columns = Math.ceil(width / tile), rows = Math.ceil(height / tile);
    if (grid && (!volume || volume.width !== columns || volume.height !== rows)) {
      if (Math.max(columns, rows, slices + 1) > device.limits.maxTextureDimension3D) {
        throw new Error("Fog volume exceeds the adapter's maximum 3D texture size.");
      }
      volume?.destroy();
      volume = device.createTexture({
        label: "cumulative froxel fog", size: [columns, rows, slices + 1], dimension: "3d", format: "rgba16float",
        usage: GPUTextureUsage.STORAGE_BINDING | GPUTextureUsage.TEXTURE_BINDING
      });
      volumeView = volume.createView();
    }
    const occlusion = executor.occlusion ?? executor.occlusionStandIn;
    const resources = [pipeline, executor.globalsBuffer, executor.shadowMap, executor.pointShadowMap, executor.spotShadowMap,
      executor.localLightBuffer, executor.clusterBuffer, executor.envCube, executor.depth, executor.hdr, executor.bloom, occlusion, volumeView];
    if (!cached || !resources.every((item, index) => cached.resources[index] === item)) {
      const lighting = [[0, { buffer: executor.globalsBuffer }], [5, executor.shadowView(executor.shadowMap)],
        [6, executor.shadowSampler], [12, executor.shadowView(executor.pointShadowMap)], [13, executor.shadowView(executor.spotShadowMap)],
        [14, { buffer: executor.localLightBuffer }], [15, { buffer: executor.clusterBuffer }]];
      const environment = [...lighting, [7, executor.envCube.createView({ dimension: "cube" })], [8, executor.envSampler]];
      const targets = [[0, hdrView], [1, executor.depth.createView()],
        [2, executor.bloom.createView({ baseMipLevel: 0, mipLevelCount: 1 })], [3, occlusion.createView()]];
      if (grid) targets.push([4, volumeView]);
      cached = { resources, environment: bind(pipeline, 0, environment), targets: bind(pipeline, 1, targets) };
      if (grid) {
        cached.lighting = bind(mode.compute, 0, lighting);
        cached.storage = bind(mode.compute, 1, [[5, volumeView]]);
      }
    }
    if (grid) {
      const pass = executor.beginPass(encoder, executor.kinds.output, {}, true);
      pass.setPipeline(mode.compute);
      pass.setBindGroup(0, cached.lighting);
      pass.setBindGroup(1, cached.storage);
      pass.dispatchWorkgroups(Math.ceil(columns / 8), Math.ceil(rows / 8));
      pass.end();
    }
    const pass = executor.beginPass(encoder, executor.kinds.output, {
      colorAttachments: [{ view: executor.context.getCurrentTexture().createView(), loadOp: "clear", storeOp: "store" }]
    });
    pass.setPipeline(pipeline);
    pass.setBindGroup(0, cached.environment);
    pass.setBindGroup(1, cached.targets);
    pass.draw(3);
    pass.end();
  };
  return {
    mode(name) {
      if (!modes.has(name)) throw new Error("Unknown fog mode " + name);
      current = name;
    },
    dispose() {
      executor.outputPass = originalOutput;
      volume?.destroy();
      cached = null;
    },
    get modeName() { return current; },
    get dimensions() { return volume ? [volume.width, volume.height, volume.depthOrArrayLayers] : null; }
  };
};
