// Purpose: generate a self-contained browser probe for comparing ray marching with a cumulative fog volume.
// Usage: dotnet run --project tools/bench/froxel -- <output-script.js>
// Last modified: 2026-12-03
using System.Text.Json;
using Sufficit.Graphics.WebGpu;

if (args.Length != 1)
    throw new ArgumentException("Specify an output file for the generated browser probe.");

var families = new Dictionary<int, Dictionary<string, string>>();
foreach (var samples in new[] { 1, 4 })
{
    var variants = families[samples] = new Dictionary<string, string>();
    foreach (var steps in new[] { 16, 32 })
    {
        var source = WgslSources.Get("output", samples, false, 16, steps);
        source = ReplaceToken(source, "localShadow(light, p, vec3f(0.0), false)",
            "select(1.0, localShadow(light, p, vec3f(0.0), false), fogLocalShadows)");
        source = ReplaceToken(source, "scattered += lightAt(light,", "scattered += fogLocalIntensity * lightAt(light,");
        variants[steps.ToString()] = "override fogLocalIntensity: f32 = 1.0;\noverride fogLocalShadows: bool = true;\noverride densityMultiplier: f32 = 1.0;\n"
            + ReplaceToken(source, "return g.fog.w * exp(", "return densityMultiplier * g.fog.w * exp(");
    }
    var baseline = variants["32"];
    variants["256"] = ReplaceToken(baseline, "let steps = 32;", "let steps = 256;");
    var rayLighting = Between(baseline, "var ambient = g.fog.rgb;", "for (var s = 0;");
    var cellLighting = Between(baseline, "var scattered = constantLight;", "let stepTransmittance");
    var volume = VolumeShader().Replace("$RAY$", rayLighting).Replace("$LIGHT$", cellLighting);
    variants["grid"] = ReplaceToken(baseline, "let fogged = volumetrics(", "let fogged = sampleVolume(") + "\n" + volume;
}

var hook = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "hook.js"));
var output = Path.GetFullPath(args[0]);
Directory.CreateDirectory(Path.GetDirectoryName(output)!);
File.WriteAllText(output, "globalThis.fogGridSources=" + JsonSerializer.Serialize(families) + ";\n" + hook + "\nvoid 0;");
Console.WriteLine(output);

static string ReplaceToken(string source, string token, string replacement)
{
    if (!source.Contains(token, StringComparison.Ordinal))
        throw new InvalidOperationException($"Output WGSL no longer contains '{token}'.");
    return source.Replace(token, replacement, StringComparison.Ordinal);
}

static string Between(string source, string start, string end)
{
    var first = source.IndexOf(start, StringComparison.Ordinal);
    var last = first < 0 ? -1 : source.IndexOf(end, first + start.Length, StringComparison.Ordinal);
    if (last < 0) throw new InvalidOperationException($"Output WGSL no longer contains '{start}' followed by '{end}'.");
    return source[first..last];
}

static string VolumeShader() => """
        @group(1) @binding(5) var volumeOut: texture_storage_3d<rgba16float, write>;
        @group(1) @binding(4) var fogGrid: texture_3d<f32>;
        override gridFar: f32 = 150.0;
        override gridSubsteps: u32 = 1u;
        override gridBandNear: f32 = 0.0;
        override gridBandFar: f32 = 0.0;
        const bandStart: f32 = 0.125;
        const bandEnd: f32 = 0.75;

        fn radialDistance(fraction: f32) -> f32 {
          if (gridBandNear == 0.0) { return gridFar * fraction * fraction; }
          if (fraction <= bandStart) { return gridBandNear * (fraction / bandStart); }
          if (fraction <= bandEnd) {
            return mix(gridBandNear, gridBandFar, (fraction - bandStart) / (bandEnd - bandStart));
          }
          return mix(gridBandFar, gridFar, (fraction - bandEnd) / (1.0 - bandEnd));
        }

        fn radialFraction(distanceAlongRay: f32) -> f32 {
          let depth = clamp(distanceAlongRay, 0.0, gridFar);
          if (gridBandNear == 0.0) { return sqrt(depth / gridFar); }
          if (depth <= gridBandNear) { return bandStart * (depth / gridBandNear); }
          if (depth <= gridBandFar) {
            return mix(bandStart, bandEnd, (depth - gridBandNear) / (gridBandFar - gridBandNear));
          }
          return mix(bandEnd, 1.0, (depth - gridBandFar) / (gridFar - gridBandFar));
        }

        @compute @workgroup_size(8, 8)
        fn buildVolume(@builtin(global_invocation_id) id: vec3u) {
          let sz = textureDimensions(volumeOut);
          if (any(id.xy >= sz.xy)) {return;}
          let uv = (vec2f(id.xy) + 0.5) / vec2f(sz.xy);
          let point = g.inverseViewProj * vec4f(2.0 * uv.x - 1.0, 1.0 - 2.0 * uv.y, 0.0, 1.0);
          let origin = g.cameraPos.xyz;
          let view = normalize(point.xyz / point.w - origin);
          var transmittance = 1.0;
          var light = vec3f(0.0);
          $RAY$
          textureStore(volumeOut, vec3u(id.xy, 0u), vec4f(light, transmittance));
          let slices = sz.z - 1u;
          var start = 0.0;
          for (var z = 1u; z <= slices; z++) {
            let fraction = f32(z) / f32(slices);
            let end = radialDistance(fraction);
            let dl = (end - start) / f32(gridSubsteps);
            for (var sub = 0u; sub < gridSubsteps; sub++) {
              let midpoint = select(start + (f32(sub) + 0.5) * dl, (start + end) * 0.5, gridSubsteps == 1u);
              let p = origin + view * midpoint;
              let sigma = fogDensity(p.y);
              if (sigma > 1e-6) {
                $LIGHT$
                let stepTransmittance = exp(-sigma * dl);
                light += transmittance * scattered * (1.0 - stepTransmittance);
                transmittance *= stepTransmittance;
              }
            }
            textureStore(volumeOut, vec3u(id.xy, z), vec4f(light, transmittance));
            start = end;
          }
        }
        fn sampleVolume(origin: vec3f, rayEnd: vec3f, pixel: vec2f) -> vec4f {
          let depth = distance(origin, rayEnd);
          if (depth > gridFar + 0.01) {return volumetrics(origin, rayEnd, pixel);}
          let uv = pixel / vec2f(textureDimensions(hdr));
          let planes = f32(textureDimensions(fogGrid).z);
          let z = (radialFraction(depth) * (planes - 1.0) + 0.5) / planes;
          return textureSampleLevel(fogGrid, envSampler, vec3f(uv,z), 0.0);
        }
        """;
