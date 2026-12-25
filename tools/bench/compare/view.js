// The view every engine draws. The Sufficit.Graphics viewer takes the same numbers in its query (see compare.mjs).
export const view = { radius: 60, elevation: 20, azimuth: 40, fov: 50, near: .6, far: 6000, samples: 4 };
const rad = Math.PI / 180;
export const eye = [
  view.radius * Math.cos(view.elevation * rad) * Math.sin(view.azimuth * rad),
  view.radius * Math.sin(view.elevation * rad),
  view.radius * Math.cos(view.elevation * rad) * Math.cos(view.azimuth * rad)];
export const instanced = new URLSearchParams(location.search).get("instanced") === "1";
// cpu: milliseconds of each render call; gpu: milliseconds of the latest resolved frame, null without timestamp queries.
export const stats = globalThis.comparison = { ready: false, adapter: null, cpu: [], gpu: [], draws: null };
