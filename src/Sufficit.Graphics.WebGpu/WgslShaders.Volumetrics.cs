namespace Sufficit.Graphics.WebGpu;

internal static partial class WgslShaders
{
    // Height fog with single scattering from every light: Henyey-Greenstein phase, inverse-square and cone falloff,
    // shadow-map visibility for the shadow light. Returns in-scattered radiance (rgb) and transmittance (a).
    private const string Volumetrics = """
        fn fogDensity(y: f32) -> f32 { return g.fog.w * exp(-max(y, 0.0) / max(g.fogParams.y, 0.1)); }

        fn phaseHG(cosTheta: f32, k: f32) -> f32 {
          let k2 = k * k;
          return (1.0 - k2) / (4.0 * 3.14159265 * pow(1.0 + k2 - 2.0 * k * cosTheta, 1.5));
        }

        fn lightAt(i: u32, p: vec3f, view: vec3f) -> vec3f {
          let light = g.lights[i];
          var l: vec3f;
          var radiance = light.color.rgb;
          if (light.position.w == 0.0) {
            l = -light.direction.xyz;
          } else {
            let toLight = light.position.xyz - p;
            let dist = length(toLight);
            l = toLight / max(dist, 1e-4);
            var attenuation = 1.0 / max(dist * dist, 0.25);
            if (light.direction.w > 0.0) { attenuation *= pow(clamp(1.0 - pow(dist / light.direction.w, 4.0), 0.0, 1.0), 2.0); }
            if (light.position.w == 2.0) { attenuation *= smoothstep(light.cone.x, light.color.w, dot(light.direction.xyz, -l)); }
            radiance *= attenuation;
          }
          var visibility = 1.0;
          if (i32(i) == i32(g.params.w)) { visibility = shadow(p, vec3f(0.0)); }
          return radiance * visibility * phaseHG(dot(view, -l), g.fogParams.x);
        }

        fn volumetrics(origin: vec3f, rayEnd: vec3f, pixel: vec2f) -> vec4f {
          let steps = 32;
          let total = distance(origin, rayEnd);
          let view = (rayEnd - origin) / max(total, 1e-4);
          let dl = total / f32(steps);
          // Interleaved jitter hides banding between steps.
          let jitter = fract(52.9829189 * fract(dot(pixel, vec2f(0.06711056, 0.00583715))));
          var transmittance = 1.0;
          var light = vec3f(0.0);
          var ambient = g.fog.rgb;
          if (g.ibl.z > 0.5) { ambient = ambient * irradianceSH(vec3f(0.0, 1.0, 0.0)) * g.ibl.x; }
          let count = u32(g.params.z);
          for (var s = 0; s < steps; s++) {
            let p = origin + view * ((f32(s) + jitter) * dl);
            let sigma = fogDensity(p.y);
            if (sigma <= 1e-6) { continue; }
            var scattered = ambient * 0.25;
            for (var i = 0u; i < count; i++) { scattered += lightAt(i, p, view); }
            let stepTransmittance = exp(-sigma * dl);
            // Energy-conserving integration of in-scattering over the step (Hillaire 2015).
            light += transmittance * scattered * (1.0 - stepTransmittance);
            transmittance *= stepTransmittance;
          }
          return vec4f(light, transmittance);
        }

        """;
}
