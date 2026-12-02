// Purpose: page side of the viewer's readback probe (readback=1): an OffscreenCanvas for a renderer created through the
//          worker host's JSImport channel, a MessagePort that receives PostPixelsAsync, and the results the headless test
//          (tests/visual/readback.mjs) reads from globalThis.__sgReadback.
// Usage: imported by ReadbackProbe.cs with JSHost.ImportAsync.
// Last modified: 2026-12-02
const results = (globalThis.__sgReadback ??= {});

export function offscreenCanvas(width, height) { return new OffscreenCanvas(width, height); }

// A port whose messages (WebGpuRenderer.PostPixelsAsync) are kept under results.posted.
export function messagePort() {
  const channel = new MessageChannel();
  channel.port2.onmessage = (event) => { results.posted = event.data; };
  return channel.port1;
}

export function go() { return globalThis.__sgProbeGo === true; }

export function publish(key, width, height, format, data) { results[key] = { width, height, format, data: data.slice() }; }

export function done(json) { results.done = JSON.parse(json); }
