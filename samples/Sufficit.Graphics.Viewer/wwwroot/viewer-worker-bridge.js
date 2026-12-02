// Purpose: what ViewerWorker (C#, in the rendering worker of worker=1) imports with [JSImport]: posting the status line,
//          the bar's controls, the overlay snapshot, files to save and the probe's results to the page, and the WebGPU probe
//          facts.
// Usage: JSHost.ImportAsync("viewer-worker-bridge", <url>) in ViewerWorker.Start.
// Last modified: 2026-12-02
import { probe as executorProbe } from "./_content/Sufficit.Graphics.WebGpu/sufficit-graphics-webgpu.js";

export function status(text, error) { self.postMessage({ viewer: "status", text, error }); }

export function controls(json) { self.postMessage({ viewer: "controls", json }); }

export function overlay(json) { self.postMessage({ viewer: "overlay", json }); }

export function unavailable(message, hint) { self.postMessage({ viewer: "unavailable", message, hint }); }

// Bytes for the page to save as a file (the overlay's .sgcap capture); the memory view is copied before C# continues.
export function download(view, name) {
  const data = view.slice();
  self.postMessage({ viewer: "download", name, data }, [data.buffer]);
}

export function done(json) { self.postMessage({ viewer: "done", json }); }

// The same facts WebGpuRenderer.ProbeAsync reads on a page, as JSON; C# decides what they mean (WebGpuAvailability).
export async function probe() { return JSON.stringify(await executorProbe()); }
