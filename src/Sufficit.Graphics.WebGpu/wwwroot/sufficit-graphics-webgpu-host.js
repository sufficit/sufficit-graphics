// Executor host for a .NET WebAssembly runtime without Blazor (a dedicated worker on an OffscreenCanvas).
// C# reaches these functions through [JSImport] (WorkerExecutorInterop) and the executor calls C# back through the
// [JSExport] entry points of WorkerExports, keyed by renderer id. Byte arrays arrive as memory views that are valid only
// during the call, so each one is copied before anything awaits.
import { create as createExecutor, adapterFacts as executorAdapterFacts } from "./sufficit-graphics-webgpu.js";

const copy = (view) => view.slice();

// The adapter's description and optional features as JSON ("null" without an adapter); C# decides the quality from them.
export async function adapterFacts() { return JSON.stringify(await executorAdapterFacts()); }

export async function create(canvas, optionsJson, renderer) {
  const options = JSON.parse(optionsJson);
  const runtime = globalThis.getDotnetRuntime?.(0);
  if (!runtime) throw new Error("Sufficit.Graphics: no .NET runtime in this context.");
  const exports = (await runtime.getAssemblyExports(options.assembly)).Sufficit.Graphics.WebGpu.WorkerExports;
  const callbacks = {
    invokeMethodAsync: async (name, ...args) => {
      switch (name) {
        case "OnFrame": {
          const [seconds, width, height, full, canvasScale = 1] = args;
          const size = await exports.Frame(renderer, seconds, width, height, !!full, canvasScale);
          if (size <= 0) return new Uint8Array(0);
          const view = exports.AsyncPacket(renderer);
          try { return view.slice(); } finally { view.dispose(); }
        }
        case "OnRenderScaleChanged": return exports.RenderScaleChanged(renderer, ...args);
        case "OnDrag": return exports.Drag(renderer, args[0], args[1]);
        case "OnClick": return exports.Click(renderer, args[0], args[1], args[2] ?? 0);
        case "OnWheel": return exports.Wheel(renderer, args[0]);
        case "OnDiagnostic": {
          const [kind, message = "", detail = null, resource = -1, line = 0, column = 0, count = 1] = args;
          // A diagnostic can arrive while execute() borrows the WASM heap for a frame packet.
          // Re-enter .NET after that synchronous draw returns: heap growth detaches the JS view.
          await Promise.resolve();
          return exports.Diagnostic(renderer, kind, message, detail, resource, line, column, count);
        }
        case "OnAnnotations": return exports.Annotations(renderer);
        case "OnAnnotationNames": return exports.AnnotationNames(renderer);
        default: throw new Error(`Sufficit.Graphics: unknown callback ${name}.`);
      }
    },
  };
  return await createExecutor(canvas, options, callbacks);
}

export function createTexture(api, id, data, mime, srgb, wrapS, wrapT, nearest, label, width, height) {
  return api.createTexture(id, copy(data), mime, srgb, wrapS, wrapT, nearest, label, width, height);
}

export function updateTexture(api, id, data, mime, width, height) {
  return Promise.resolve(api.updateTexture(id, copy(data), mime, width, height));
}

// Pixel readback of the next frame: the Uint8Array goes to C# as a JSObject, which copies it with copyBytes.
export function readPixels(api, x, y, width, height, linear) { return api.readPixels(x, y, width, height, linear); }

export function copyBytes(source, target) { target.set(source); }

// Pixels C# unpacked, posted to the page (WebGpuRenderer.PostPixelsAsync); the copy's buffer is transferred.
export function postPixels(target, renderer, tag, width, height, format, data) {
  const bytes = data.slice();
  (target ?? globalThis).postMessage({ sufficitGraphics: "pixels", renderer, tag, width, height, format, data: bytes }, [bytes.buffer]);
}

export function updateMaterial(api, id, uniform) { api.updateMaterial(id, copy(uniform)); }

export async function createMaterial(api, id, uniform, textures, label) {
  return api.createMaterial(id, copy(uniform), textures, label);
}

export async function createMesh(api, id, positions, normals, uvs, colors, joints, weights, tangents, indices, indexCount, label) {
  return api.createMesh(id, copy(positions), copy(normals), copy(uvs), copy(colors), copy(joints), copy(weights),
    copy(tangents), copy(indices), indexCount, label);
}

// The same calls without a promise: a frame that only adds or drops meshes stays synchronous.
export function createMeshNow(api, id, positions, normals, uvs, colors, joints, weights, tangents, indices, indexCount, label) {
  api.createMesh(id, copy(positions), copy(normals), copy(uvs), copy(colors), copy(joints), copy(weights),
    copy(tangents), copy(indices), indexCount, label);
}

// Raw texels need no decoder: createTexture finishes them before it returns its promise (and reports its own errors).
export function createRawTextureNow(api, id, data, mime, srgb, wrapS, wrapT, nearest, label, width, height) {
  void api.createTexture(id, copy(data), mime, srgb, wrapS, wrapT, nearest, label, width, height);
}

export function createMaterialNow(api, id, uniform, textures, label) { api.createMaterial(id, copy(uniform), textures, label); }

export function releaseNow(api, meshes, materials, textures) { api.release(meshes, materials, textures); }

export async function createMorph(api, deltas) { return api.createMorph(copy(deltas)); }

export async function createPipeline(api, id, blend, cull, topology, mask, label, overdraw, features) {
  return api.createPipeline(id, blend, cull, topology, mask, label, overdraw, features);
}

export async function release(api, meshes, materials, textures) { return api.release(meshes, materials, textures); }

export function createEnvironment(api, width, height, equirect, baseSize, specularSize, roughness, samples, lutSize, lut) {
  return Promise.resolve(api.createEnvironment(width, height, copy(equirect), baseSize, specularSize, roughness, samples, lutSize, copy(lut)));
}

// Methods without arguments: clear, clearEnvironment, recover, dispose.
export async function call(api, method) { return api[method](); }

export async function stats(api) { return JSON.stringify(await api.stats()); }

export async function timings(api) { return JSON.stringify((await api.timings()) ?? null); }

export async function maxTextureDimension(api) { return await api.maxTextureDimension(); }

export async function reloadShaders(api, shadersJson) { return api.reloadShaders(JSON.parse(shadersJson)); }

// The host reports the CSS size and pixel ratio; the executor owns the OffscreenCanvas's backing size (the ratio capped
// by maxPixelRatio and, under dynamic resolution, reduced toward minPixelRatio as C# asks in header word 45).
export function resize(api, width, height, ratio) { api.resize(width, height, ratio); }

export function pointer(api, kind, x, y, button, width, height) {
  switch (kind) {
    case "down": api.pointerDown(x, y, button); break;
    case "move": api.pointerMove(x, y); break;
    case "up": api.pointerUp(x, y, width, height); break;
    default: api.pointerCancel();
  }
}

export function wheel(api, delta) { api.wheel(delta); }

// Annotation placements go to the page with postMessage on the target (null: this worker's global scope); the page
// positions its label elements with receiveAnnotations() of sufficit-graphics-webgpu-annotations.js.
export function annotationTarget(api, target) { api.annotationTarget(target ?? globalThis); }
