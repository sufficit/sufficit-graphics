// Purpose: page side of the viewer's worker mode (worker=1). Transfers the canvas to a dedicated module worker
//          (viewer-worker.js) as an OffscreenCanvas, forwards its CSS size and pointer and wheel input, writes the status
//          line the worker posts, places the annotation labels through receiveAnnotations() (C28), saves the overlay's
//          "Frame PNG" readbacks and .sgcap captures and relays the readback probe (readback=1, tests/visual/readback.mjs) to
//          globalThis.__sgReadback.
// Usage: imported by Pages/WorkerView.razor: start(canvas, labels, status, dotnet, overlay), command(name, value),
//        file(name, bytes), stop().
// Last modified: 2026-12-02
import { receiveAnnotations } from "./_content/Sufficit.Graphics.WebGpu/sufficit-graphics-webgpu-annotations.js";

let worker = null;
let stopped = null;

export function start(canvas, labels, status, dotnet, overlay) {
  const query = new URLSearchParams(location.search);
  const reason = typeof canvas.transferControlToOffscreen !== "function" ? "This browser cannot hand a canvas to a worker (OffscreenCanvas)."
    : typeof Worker === "undefined" ? "This browser has no web workers." : null;
  if (reason) {
    dotnet.invokeMethodAsync("Unavailable", reason, "Open the viewer without worker=1.");
    return;
  }
  const offscreen = canvas.transferControlToOffscreen();
  worker = new Worker(new URL("viewer-worker.js", document.baseURI), { type: "module" });
  const size = () => {
    const r = canvas.getBoundingClientRect();
    return { width: r.width, height: r.height, ratio: globalThis.devicePixelRatio || 1 };
  };
  worker.postMessage({ type: "init", canvas: offscreen, uri: location.href, base: document.baseURI, ...size() }, [offscreen]);

  // The canvas keeps its CSS size; the executor in the worker sizes the backing store from it (WebGpuRenderer.ResizeAsync).
  let last = "";
  const observer = new ResizeObserver(() => {
    const s = size(), key = `${s.width}x${s.height}@${s.ratio}`;
    if (key !== last) { last = key; worker.postMessage({ type: "size", ...s }); }
  });
  observer.observe(canvas);

  // Pointer and wheel input in CSS pixels relative to the canvas, as the executor's own listeners read a DOM canvas.
  const local = (e) => { const r = canvas.getBoundingClientRect(); return { x: e.clientX - r.left, y: e.clientY - r.top, width: r.width, height: r.height }; };
  const listening = new AbortController(), signal = listening.signal;
  canvas.addEventListener("pointerdown", (e) => { worker.postMessage({ type: "pointer", kind: "down", button: e.button, ...local(e) }); canvas.setPointerCapture(e.pointerId); }, { signal });
  canvas.addEventListener("pointermove", (e) => worker.postMessage({ type: "pointer", kind: "move", button: 0, ...local(e) }), { signal });
  canvas.addEventListener("pointerup", (e) => worker.postMessage({ type: "pointer", kind: "up", button: e.button, ...local(e) }), { signal });
  canvas.addEventListener("pointercancel", () => worker.postMessage({ type: "pointer", kind: "cancel", button: 0, x: 0, y: 0, width: 0, height: 0 }), { signal });
  canvas.addEventListener("wheel", (e) => { e.preventDefault(); worker.postMessage({ type: "wheel", delta: e.deltaY }); }, { passive: false, signal });

  // Labels: crowd names (demo=crowd&names=1) or numbered hotspots (annotations=1) that open on click, as on the main thread.
  const names = query.get("demo") === "crowd";
  const create = (name, index) => {
    const holder = document.createElement("div");
    holder.style.transition = "opacity .2s";
    if (names) {
      const label = Object.assign(document.createElement("span"), { className: "crowd-name", textContent: name });
      holder.append(label);
      return holder;
    }
    const button = Object.assign(document.createElement("button"), { className: "hotspot", title: name });
    button.append(Object.assign(document.createElement("span"), { className: "dot", textContent: String(index + 1) }));
    button.addEventListener("click", () => {
      const open = !button.classList.contains("open");
      for (const other of labels.querySelectorAll(".hotspot.open")) { other.classList.remove("open"); other.querySelector(".label")?.remove(); }
      if (open) { button.classList.add("open"); button.append(Object.assign(document.createElement("span"), { className: "label", textContent: name })); }
      worker.postMessage({ type: "command", name: "annotation", value: String(index) });
    });
    holder.append(button);
    return holder;
  };
  const stopLabels = receiveAnnotations(worker, canvas, labels, { create });

  // readback=1: the probe's results, read by tests/visual/readback.mjs; the page's go flag is forwarded once.
  const results = (globalThis.__sgReadback ??= {});
  let probe = 0;
  if (query.has("readback")) probe = setInterval(() => {
    if (globalThis.__sgProbeGo !== true) return;
    clearInterval(probe);
    worker.postMessage({ type: "probe" });
  }, 100);

  worker.addEventListener("message", (event) => {
    const message = event.data;
    if (!message || typeof message !== "object") return;
    if (message.sufficitGraphics === "pixels") {
      if (message.tag === "png") savePng(message);
      else results[message.tag] = { width: message.width, height: message.height, format: message.format, data: message.data };
      return;
    }
    switch (message.viewer) {
      case "status":
        status.textContent = message.text;
        status.className = message.error ? "error" : "";
        break;
      case "controls": dotnet.invokeMethodAsync("Controls", message.json); break;
      case "overlay": if (overlay) dotnet.invokeMethodAsync("Overlay", message.json); break;
      case "unavailable":
        status.textContent = `${message.message} ${message.hint}`;
        status.className = "error";
        dotnet.invokeMethodAsync("Unavailable", message.message, message.hint);
        break;
      case "done": results.done = JSON.parse(message.json); break;
      case "download": save(new Blob([message.data], { type: "application/octet-stream" }), message.name); break;
    }
  });
  worker.addEventListener("error", (e) => { status.textContent = `The rendering worker failed: ${e.message}`; status.className = "error"; });

  stopped = () => { listening.abort(); observer.disconnect(); stopLabels(); clearInterval(probe); worker.terminate(); worker = null; };
}

// A control of the bar or the overlay (see ViewerWorker.Command).
export function command(name, value) { worker?.postMessage({ type: "command", name, value }); }

// A file chosen on the page; the "open" command parses the files sent so far.
export function file(name, bytes) { worker?.postMessage({ type: "file", name, data: bytes }, [bytes.buffer]); }

export function stop() { stopped?.(); stopped = null; }

// "Frame PNG" of the overlay: the worker posts the pixels (PostPixelsAsync) and the page encodes and saves them.
function savePng({ width, height, data }) {
  const canvas = Object.assign(document.createElement("canvas"), { width, height });
  canvas.getContext("2d").putImageData(new ImageData(new Uint8ClampedArray(data.buffer, data.byteOffset, data.byteLength), width, height), 0, 0);
  canvas.toBlob((blob) => save(blob, "frame.png"), "image/png");
}

function save(blob, name) {
  const url = URL.createObjectURL(blob);
  const link = Object.assign(document.createElement("a"), { href: url, download: name });
  document.body.append(link);
  link.click();
  link.remove();
  setTimeout(() => URL.revokeObjectURL(url), 10000);
}
