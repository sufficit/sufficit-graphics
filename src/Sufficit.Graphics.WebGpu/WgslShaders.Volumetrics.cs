namespace Sufficit.Graphics.WebGpu;

internal static partial class WgslShaders
{
    internal static int ValidateFogSteps(int steps) => steps is 8 or 16 or 32 ? steps
        : throw new ArgumentOutOfRangeException(nameof(steps), steps, "Fog steps must be 8, 16 or 32.");

    // Height fog with single scattering from the directional lights and the clustered local lights: Henyey-Greenstein phase, inverse-square and cone falloff,
    // shadow-map visibility for the shadow light and the point lights with cube shadows. Returns in-scattered radiance (rgb) and transmittance (a).
    private const string Volumetrics = """
        fn fogDensity(y: f32) -> f32 { return g.fog.w * exp(-max(y, 0.0) / max(g.fogParams.y, 0.1)); }

        fn phaseHG(cosTheta: f32, k: f32) -> f32 {
          let k2 = k * k;
          return (1.0 - k2) / (4.0 * 3.14159265 * pow(1.0 + k2 - 2.0 * k * cosTheta, 1.5));
        }

        fn lightAt(light: Light, visibility: f32, p: vec3f, view: vec3f) -> vec3f {
          let incoming = incident(light, p, 0.25);
          return incoming[1] * visibility * phaseHG(dot(view, -incoming[0]), g.fogParams.x);
        }

        fn volumetrics(origin: vec3f, rayEnd: vec3f, pixel: vec2f) -> vec4f {
          let steps = $FOG_STEPS$;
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
          // Directional irradiance and scattering phase are constant along this view ray. Only one directional
          // light can cast a cascade shadow; its visibility and the clustered local lights still vary per step.
          var constantLight = ambient * 0.25;
          var sunRadiance = vec3f(0.0);
          let shadowIndex = i32(g.params.w);
          let hasShadow = shadowIndex >= 0 && u32(shadowIndex) < count && g.shadowParams.w >= 0.5;
          for (var i = 0u; i < count; i++) {
            let sun = g.lights[i];
            let radiance = sun.color.rgb * phaseHG(dot(view, sun.direction.xyz), g.fogParams.x);
            if (hasShadow && i32(i) == shadowIndex) { sunRadiance = radiance; } else { constantLight += radiance; }
          }
          for (var s = 0; s < steps; s++) {
            let p = origin + view * ((f32(s) + jitter) * dl);
            let sigma = fogDensity(p.y);
            if (sigma <= 1e-6) { continue; }
            var scattered = constantLight;
            if (hasShadow) { scattered += sunRadiance * shadow(p, vec3f(0.0)); }
            let range = localRange(p);
            for (var k = 0u; k < range.y; k++) {
              let light = localLight(range, k);
              scattered += lightAt(light, localShadow(light, p, vec3f(0.0), false), p, view);
            }
            let stepTransmittance = exp(-sigma * dl);
            // Energy-conserving integration of in-scattering over the step (Hillaire 2015).
            light += transmittance * scattered * (1.0 - stepTransmittance);
            transmittance *= stepTransmittance;
          }
          return vec4f(light, transmittance);
        }

        """;
}
