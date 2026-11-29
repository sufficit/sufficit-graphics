// Purpose: render every glTF Render Fidelity scenario with Sufficit.Graphics in parallel, calling render.mjs with the
//          same arguments the generator's "command" renderer protocol uses (the generator itself runs one at a time).
// Usage: node render-all.mjs [--jobs 4] [--missing-only] [scenario filter]
//        Run from the generator root, with render.mjs copied to test/renderers/sufficit-graphics/.
// Last modified: 2026-11-29
import { spawn } from "node:child_process";
import { existsSync, readFileSync } from "node:fs";
import { join, resolve } from "node:path";

const args = process.argv.slice(2);
const jobs = args.includes("--jobs") ? Number(args[args.indexOf("--jobs") + 1]) : 4;
const missingOnly = args.includes("--missing-only");
const filter = args.filter((arg, index) => !arg.startsWith("--") && args[index - 1] !== "--jobs")[0] ?? "";
const name = "sufficit-graphics";
const defaults = { lighting: "../../../environments/lightroom_14b.hdr", dimensions: { width: 768, height: 768 },
  target: { x: 0, y: 0, z: 0 }, orbit: { theta: 0, phi: 90, radius: 1 }, verticalFoV: 45, renderSkybox: false };

const config = JSON.parse(readFileSync("test/config.json", "utf8"));
const queue = config.scenarios
  .filter((scenario) => scenario.name.includes(filter) && !(scenario.exclude ?? []).includes(name))
  .map((scenario) => ({ ...defaults, ...scenario, dimensions: { ...defaults.dimensions, ...scenario.dimensions },
    target: { ...defaults.target, ...scenario.target }, orbit: { ...defaults.orbit, ...scenario.orbit } }))
  .map((scenario) => ({ scenario, outputFile: resolve("test/goldens", scenario.name, `${name}-golden.png`) }))
  .filter((job) => !(missingOnly && existsSync(job.outputFile)));

const failures = [];
let done = 0;
const total = queue.length;
async function worker() {
  for (let job = queue.shift(); job != null; job = queue.shift()) {
    const started = Date.now();
    const { code, output } = await new Promise((ok) => {
      const child = spawn("node", [join("test/renderers", name, "render.mjs"), JSON.stringify(job)]);
      let output = "";
      child.stdout.on("data", (data) => (output += data));
      child.stderr.on("data", (data) => (output += data));
      child.on("close", (code) => ok({ code, output }));
    });
    done++;
    const seconds = ((Date.now() - started) / 1000).toFixed(0);
    if (code === 0) console.log(`[${done}/${total}] ${job.scenario.name} ${seconds}s`);
    else {
      failures.push(job.scenario.name);
      console.log(`[${done}/${total}] FAIL ${job.scenario.name}: ${output.trim().split("\n").slice(-3).join(" | ").slice(0, 400)}`);
    }
  }
}
await Promise.all(Array.from({ length: jobs }, worker));
console.log(failures.length ? `Failed: ${failures.join(", ")}` : "All scenarios rendered.");
process.exit(failures.length ? 1 : 0);
