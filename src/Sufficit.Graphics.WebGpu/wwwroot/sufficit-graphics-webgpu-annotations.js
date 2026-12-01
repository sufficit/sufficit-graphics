// Purpose: position the annotation overlay of a WebGpuView over the canvas. C# projects every annotation and decides
//          whether it is shown (AnnotationLayout); this module only moves the elements Blazor rendered.
// Usage: imported by sufficit-graphics-webgpu.js. The overlay is the canvas's next sibling, marked data-sg-annotations,
//        with one child per annotation in the order of Scene.Annotations. A page whose renderer runs in a worker imports
//        receiveAnnotations() and gives it the Worker (or MessagePort), the canvas element and an overlay element.
// Last modified: 2026-12-01 (receiveAnnotations for a renderer in a worker)

// Visibility codes of AnnotationVisibility, in order.
const states = ["visible", "offscreen", "facing-away", "occluded"];

// The overlay element, or null when the view has none (then the frame loop asks C# for nothing).
export function annotationLayer(canvas) {
  const layer = canvas.nextElementSibling;
  return layer && layer.hasAttribute("data-sg-annotations") && layer.childElementCount > 0 ? layer : null;
}

// data: [count, then x, y, depth, visibility per annotation]; x and y are fractions of the canvas from its top left.
export function placeAnnotations(canvas, layer, data) {
  // The overlay covers the canvas whatever the parent's positioning: both share the same offset parent.
  const left = canvas.offsetLeft, top = canvas.offsetTop, width = canvas.clientWidth, height = canvas.clientHeight;
  const box = layer._sgBox ?? (layer._sgBox = []);
  if (box[0] !== left || box[1] !== top || box[2] !== width || box[3] !== height) {
    Object.assign(layer.style, { left: `${left}px`, top: `${top}px`, width: `${width}px`, height: `${height}px` });
    layer._sgBox = [left, top, width, height];
  }
  const count = Math.min(data[0] | 0, layer.children.length);
  for (let i = 0; i < count; i++) {
    const element = layer.children[i], at = 1 + i * 4;
    const x = Math.round(data[at] * width * 10) / 10, y = Math.round(data[at + 1] * height * 10) / 10, state = data[at + 3] | 0;
    // Only what changed touches the DOM: a still view writes nothing.
    const last = element._sgPlace;
    if (last && last[0] === x && last[1] === y && last[2] === state) continue;
    element._sgPlace = [x, y, state];
    element.style.transform = `translate(${x}px, ${y}px) translate(-50%, -50%)`;
    if (last && last[2] === state) continue;
    const visible = state === 0;
    element.dataset.visible = visible ? "true" : "false";
    element.dataset.state = states[state] ?? "offscreen";
    // Off screen: gone. Facing away or occluded: faded out (CSS can override --sg-annotation-hidden-opacity).
    element.style.visibility = state === 1 ? "hidden" : "visible";
    element.style.opacity = visible ? "1" : "var(--sg-annotation-hidden-opacity, 0)";
    element.style.pointerEvents = visible ? "auto" : "none";
  }
}

// One label per annotation name when the page gives no create option: plain text, styled by the page (.sg-annotation).
function defaultLabel(name) {
  const element = document.createElement("div");
  element.className = "sg-annotation";
  element.textContent = name;
  return element;
}

// Page side of a renderer in a worker (WebGpuRenderer.SendAnnotations): listens on source (the Worker or a MessagePort)
// for the names and placements the worker posts, keeps one child of layer per annotation (create(name, index) builds it;
// default: a div.sg-annotation with the name) and positions them over canvas as the main-thread overlay does. Placements
// of an older list version are ignored. layer must share the canvas's offset parent. Returns a function that stops
// listening.
export function receiveAnnotations(source, canvas, layer, { create = defaultLabel, renderer = null } = {}) {
  Object.assign(layer.style, { position: "absolute", left: "0px", top: "0px", width: "0px", height: "0px", overflow: "hidden", pointerEvents: "none" });
  let version = null;
  const handler = (event) => {
    const message = event.data;
    if (!message || typeof message !== "object" || (renderer !== null && message.renderer !== renderer)) return;
    if (message.sufficitGraphics === "annotation-names") {
      layer.replaceChildren(...message.names.map((name, index) => {
        const element = create(name, index);
        Object.assign(element.style, { position: "absolute", left: "0px", top: "0px", visibility: "hidden" });
        return element;
      }));
      layer._sgBox = null;
      version = message.version;
    } else if (message.sufficitGraphics === "annotations" && message.version === version) placeAnnotations(canvas, layer, message.data);
  };
  source.addEventListener("message", handler);
  return () => source.removeEventListener("message", handler);
}
