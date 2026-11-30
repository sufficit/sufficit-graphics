// Purpose: position the annotation overlay of a WebGpuView over the canvas. C# projects every annotation and decides
//          whether it is shown (AnnotationLayout); this module only moves the elements Blazor rendered.
// Usage: imported by sufficit-graphics-webgpu.js. The overlay is the canvas's next sibling, marked data-sg-annotations,
//        with one child per annotation in the order of Scene.Annotations.
// Last modified: 2026-11-30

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
