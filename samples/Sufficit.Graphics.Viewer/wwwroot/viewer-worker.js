// Purpose: the viewer's rendering worker (worker=1). Boots the viewer's own .NET WebAssembly runtime (the published
//          _framework/dotnet.js, without Blazor: the page already downloaded and cached the same files) and hands the
//          transferred OffscreenCanvas to ViewerWorker, which creates the renderer through the library's worker host
//          (WebGpuRenderer.CreateAsync(JSObject, ...)). Size, input, commands and files from the page go to its exports.
// Usage: new Worker("viewer-worker.js", { type: "module" }) from viewer-worker-page.js; first message { type: "init", canvas, uri,
//        base, width, height, ratio } with the canvas transferred.
// Last modified: 2026-12-02

// GitHub Pages' CDN sometimes answers a boot resource with a transient 503 (see index.html): retry with back-off.
async function fetchWithRetry(uri, integrity) {
  let last;
  for (let attempt = 0; attempt < 4; attempt++) {
    if (attempt > 0) await new Promise((ok) => setTimeout(ok, 500 * 2 ** (attempt - 1)));
    try {
      const response = await fetch(uri, { cache: attempt > 0 ? "reload" : "no-cache", integrity });
      if (response.ok) return response;
      last = new Error(`HTTP ${response.status} for ${uri}`);
      if (response.status < 500) break;
    } catch (error) { last = error; }
  }
  throw last;
}

const viewer = import("./_framework/dotnet.js").then(async ({ dotnet }) => {
  const runtime = await dotnet
    .withResourceLoader((type, name, defaultUri, integrity) => type === "dotnetjs" ? defaultUri : fetchWithRetry(defaultUri, integrity))
    .create();
  const exports = await runtime.getAssemblyExports(runtime.getConfig().mainAssemblyName);
  return exports.Sufficit.Graphics.Viewer.ViewerWorker;
});

// Messages that arrive while the runtime boots are handled in order once it is ready.
let queue = Promise.resolve();
// The .NET runtime may use self.onmessage for its own purposes: listen with addEventListener.
self.addEventListener("message", (event) => {
  const message = event.data ?? {};
  queue = queue.then(() => handle(message)).catch((error) =>
    self.postMessage({ viewer: "status", text: `The rendering worker failed: ${error?.message ?? error}`, error: true }));
});

async function handle(message) {
  const exports = await viewer;
  switch (message.type) {
    case "init":
      // Not awaited: the renderer starts while later messages (size, input) are handled.
      exports.Start(message.canvas, message.uri, message.base, message.width, message.height, message.ratio).catch((error) =>
        self.postMessage({ viewer: "status", text: `The rendering worker failed: ${error?.message ?? error}`, error: true }));
      break;
    case "size": exports.Resize(message.width, message.height, message.ratio); break;
    case "pointer": exports.Pointer(message.kind, message.x, message.y, message.button, message.width, message.height); break;
    case "wheel": exports.Wheel(message.delta); break;
    case "command": exports.Command(message.name, message.value ?? "").catch((error) => console.error(error)); break;
    case "file": exports.File(message.name, message.data); break;
    case "probe": exports.ProbeGo(); break;
  }
}
