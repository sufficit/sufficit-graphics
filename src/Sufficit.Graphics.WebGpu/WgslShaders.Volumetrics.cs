namespace Sufficit.Graphics.WebGpu;

internal static partial class WgslShaders
{
    internal static int ValidateFogSteps(int steps) => steps is 8 or 16 or 32 ? steps
        : throw new ArgumentOutOfRangeException(nameof(steps), steps, "Fog steps must be 8, 16 or 32.");

    // Height fog with single scattering from the directional lights and the clustered local lights: Henyey-Greenstein phase, inverse-square and cone falloff,
    // shadow-map visibility for the shadow light and the point lights with cube shadows. Returns in-scattered radiance (rgb) and transmittance (a).
    private const string Volumetrics = """
        fn fogDensity(y: f32) -> f32 { return g.fog.w * exp(-max(y, 0.0) / max(g.fogParams.y, 0.1)); }

        // Mean of the height falloff between two heights: exact integral, or the midpoint where the difference would cancel.
        fn meanFalloff(y0: f32, y1: f32) -> f32 {
          let h = max(g.fogParams.y, 0.1);
          let dy = y1 - y0;
          if (abs(dy) < 0.01 * h) { return exp(-max((y0 + y1) * 0.5, 0.0) / h); }
          let f0 = min(y0, 0.0) + h * (1.0 - exp(-max(y0, 0.0) / h));
          let f1 = min(y1, 0.0) + h * (1.0 - exp(-max(y1, 0.0) / h));
          return (f1 - f0) / dy;
        }

        // Whether every local light that can reach the ray is a point light without a shadow map, so its scattering can
        // be integrated on its own (pointScattering). Many lights are left to the clusters.
        fn lightsIntegrateAlone(origin: vec3f, view: vec3f, total: f32) -> bool {
          let count = u32(g.clusterParams.w);
          if (count > 32u) { return false; }
          for (var i = 0u; i < count; i++) {
            if (localLights[i].position.w == 1.0 && localLights[i].cone.y <= 0.5) { continue; }
            if (all(localLights[i].color.rgb <= vec3f(0.0))) { continue; }
            let reach = localLights[i].direction.w;
            if (reach <= 0.0) { return false; }
            let center = localLights[i].position.xyz - origin;
            let offset = center - view * clamp(dot(center, view), 0.0, total);
            if (dot(offset, offset) < reach * reach) { return false; }
          }
          return true;
        }

        fn phaseHG(cosTheta: f32, k: f32) -> f32 {
          let k2 = k * k;
          return (1.0 - k2) / (4.0 * 3.14159265 * pow(1.0 + k2 - 2.0 * k * cosTheta, 1.5));
        }

        fn lightAt(light: Light, visibility: f32, p: vec3f, view: vec3f) -> vec3f {
          let incoming = incident(light, p, 0.25);
          return incoming[1] * visibility * phaseHG(dot(view, -incoming[0]), g.fogParams.x);
        }

        // In-scattering of the point lights along the ray: four Gauss points per light, spread by the angle seen from the
        // light over the part of the ray within its reach. The change of variable cancels the inverse-square falloff, so
        // only its window, the phase and the fog are left to sample, for the four points at once.
        fn pointScattering(origin: vec3f, view: vec3f, total: f32) -> vec3f {
          var sum = vec3f(0.0);
          let count = u32(g.clusterParams.w);
          let k = g.fogParams.x;
          let height = max(g.fogParams.y, 0.1);
          for (var i = 0u; i < count; i++) {
            let color = localLights[i].color.rgb;
            let reach = localLights[i].direction.w;
            let center = localLights[i].position.xyz - origin;
            let nearest = dot(center, view);
            let away = center - view * nearest;
            let d2 = dot(away, away);
            var t0 = 0.0;
            var t1 = total;
            var window = 0.0;
            if (reach > 0.0) {
              if (d2 >= reach * reach) { continue; }
              let half = sqrt(reach * reach - d2);
              t0 = max(nearest - half, 0.0);
              t1 = min(nearest + half, total);
              window = 1.0 / (reach * reach);
            }
            if (t1 <= t0 || all(color <= vec3f(0.0))) { continue; }
            // incident() stops the falloff at half a metre: no closer peak to resolve.
            let q = max(d2, 0.25);
            let d = sqrt(q);
            let ends = atan(vec2f(t0 - nearest, t1 - nearest) / d);
            let angle = (ends.x + ends.y) * 0.5 + (ends.y - ends.x) * 0.5 * vec4f(-0.8611363, -0.3399810, 0.3399810, 0.8611363);
            let u = tan(angle);
            let t = nearest + d * u;
            let far = q * (1.0 + u * u) * window;
            let edge = max(1.0 - far * far, vec4f(0.0));
            // Henyey-Greenstein; the sine of the angle is the cosine between the ray and the light's direction.
            let b = max(1.0 + k * k - 2.0 * k * u / sqrt(1.0 + u * u), vec4f(1e-4));
            let phase = (1.0 - k * k) / (12.5663706 * b * sqrt(b));
            let y = origin.y + view.y * t;
            let middle = origin.y + view.y * (t0 + t1) * 0.5;
            let fog = g.fog.w * exp(-max(y, vec4f(0.0)) / height - g.fog.w * meanFalloff(origin.y, middle) * t);
            sum += color * (dot(edge * edge * phase * fog, vec4f(0.1739274, 0.3260726, 0.3260726, 0.1739274)) * (ends.y - ends.x) / d);
          }
          return sum;
        }

        // Cascade visibility of a fog sample: one comparison tap instead of the 3x3 filter surfaces need, since the march
        // already averages many jittered samples along the ray. Same cascade choice and cross-fade as shadow().
        fn fogShadow(p: vec3f) -> f32 {
          let pick = cascadePick(p);
          if (pick.x < 0.0) { return 1.0; }
          let c = u32(pick.x);
          var lit = fogCascade(c, p);
          if (pick.y > 0.0) {
            var next = 1.0;
            if (c + 1u < u32(g.shadowParams.y)) { next = fogCascade(c + 1u, p); }
            lit = mix(lit, next, pick.y);
          }
          return lit;
        }

        fn fogCascade(c: u32, p: vec3f) -> f32 {
          let q = cascadeCoord(c, p, vec3f(0.0));
          if (q.w < 0.5) { return 1.0; }
          return textureSampleCompareLevel(shadowMap, shadowSampler, q.xy, i32(c), q.z - g.shadowParams.x);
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
          // Without shadows along the ray the constant lighting has a closed form and each point light its own integral.
          let alone = lightsIntegrateAlone(origin, view, total);
          if (!hasShadow && alone) {
            let clear = exp(-g.fog.w * meanFalloff(origin.y, rayEnd.y) * total);
            return vec4f(constantLight * (1.0 - clear) + pointScattering(origin, view, total), clear);
          }
          // With a shadowed sun only its visibility needs the march: the point lights keep their own integral.
          if (alone) { light = pointScattering(origin, view, total); }
          for (var s = 0; s < steps; s++) {
            let p = origin + view * ((f32(s) + jitter) * dl);
            let sigma = fogDensity(p.y);
            if (sigma <= 1e-6) { continue; }
            var scattered = constantLight;
            if (hasShadow) { scattered += sunRadiance * fogShadow(p); }
            if (!alone) {
              let range = localRange(p);
              for (var k = 0u; k < range.y; k++) {
                let light = localLight(range, k);
                scattered += lightAt(light, localShadow(light, p, vec3f(0.0), false), p, view);
              }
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
