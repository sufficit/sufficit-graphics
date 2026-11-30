namespace Sufficit.Graphics.WebGpu;

internal static partial class WgslShaders
{
    /// <summary>Water surface: Gerstner waves, planar mirror, refraction with depth absorption, sun glint and foam.</summary>
    internal static string Water(bool multisampled) => Common + (multisampled
        ? "@group(1) @binding(2) var sceneDepth: texture_depth_multisampled_2d;\n"
        : "@group(1) @binding(2) var sceneDepth: texture_depth_2d;\n") + WaterBody;

    private const string WaterBody = """
        struct Wave { a: vec4f, b: vec4f }; // a: dir.x, dir.z, k, amplitude; b: omega, Q
        struct Water { ids: vec4u, center: vec4f, shallow: vec4f, deep: vec4f, waves: array<Wave, 4> };
        @group(1) @binding(0) var<uniform> water: Water;
        @group(1) @binding(1) var sceneColor: texture_2d<f32>;
        @group(1) @binding(3) var reflectionTex: texture_2d<f32>;
        @group(1) @binding(4) var linearSampler: sampler;

        struct WaterOut {
          @builtin(position) clip: vec4f, @location(0) world: vec3f, @location(1) normal: vec3f, @location(2) crest: f32,
        };

        @vertex fn vsWater(v: VIn) -> WaterOut {
          let base = (objects[water.ids.y].model * vec4f(v.position, 1.0)).xyz;
          let t = g.wind.w;
          var offset = vec3f(0.0);
          var n = vec3f(0.0, 1.0, 0.0);
          var amplitude = 0.0;
          for (var i = 0u; i < water.ids.z; i++) {
            let w = water.waves[i];
            let d = w.a.xy; let k = w.a.z; let a = w.a.w; let q = w.b.y;
            let phase = k * dot(d, base.xz) - w.b.x * t;
            let s = sin(phase); let c = cos(phase);
            offset += vec3f(q * a * d.x * c, a * s, q * a * d.y * c);
            let wa = k * a;
            n += vec3f(-d.x * wa * c, -q * wa * s, -d.y * wa * c);
            amplitude += a;
          }
          var out: WaterOut;
          out.world = base + offset;
          out.normal = normalize(n);
          out.crest = offset.y / max(amplitude, 1e-4);
          out.clip = g.viewProj * vec4f(out.world, 1.0);
          return out;
        }

        fn hash(p: vec2f) -> f32 { return fract(sin(dot(p, vec2f(127.1, 311.7))) * 43758.5453); }

        fn noise(p: vec2f) -> f32 {
          let i = floor(p); let f = fract(p); let u = f * f * (3.0 - 2.0 * f);
          return mix(mix(hash(i), hash(i + vec2f(1.0, 0.0)), u.x), mix(hash(i + vec2f(0.0, 1.0)), hash(i + vec2f(1.0, 1.0)), u.x), u.y);
        }

        // Expanding rings from raindrops: one drop per cell, random phase, normal tilted by the ring slope.
        fn rainRipples(n: vec3f, p: vec3f) -> vec3f {
          let rain = g.weather.x;
          if (rain <= 0.0) { return n; }
          var tilt = vec2f(0.0);
          for (var layer = 0; layer < 2; layer++) {
            let scale = 2.5 + f32(layer) * 1.7;
            let cell = floor(p.xz * scale);
            let local = fract(p.xz * scale) - 0.5;
            let offset = vec2f(hash(cell), hash(cell + 7.3)) - 0.5;
            let life = fract(g.wind.w * (0.8 + hash(cell + 3.1) * 0.6) + hash(cell + 1.9));
            let toCenter = local - offset * 0.6;
            let r = length(toCenter);
            let ring = sin((r - life * 0.5) * 60.0) * (1.0 - life) * (1.0 - smoothstep(0.0, 0.5, abs(r - life * 0.5) * 8.0));
            if (hash(cell + 5.7) < rain) { tilt += normalize(toCenter + 1e-5) * ring; }
          }
          return normalize(n + vec3f(tilt.x, 0.0, tilt.y) * 0.35);
        }

        fn ambientLight(n: vec3f) -> vec3f {
          if (g.ibl.z > 0.5) { return irradianceIbl(rotateY(n, -g.ibl.w)) * g.ibl.x; }
          return mix(g.groundColor.rgb, g.skyColor.rgb, n.y * 0.5 + 0.5);
        }

        @fragment fn fsWater(in: WaterOut) -> @location(0) vec4f {
          let size = vec2f(textureDimensions(sceneColor));
          let screen = in.clip.xy / size;
          var n = normalize(in.normal);
          let detail = vec2f(noise(in.world.xz * 3.0 + g.wind.w * 0.6), noise(in.world.xz * 3.0 - g.wind.w * 0.5)) - 0.5;
          n = normalize(n + vec3f(detail.x, 0.0, detail.y) * 0.08);
          n = rainRipples(n, in.world);
          let v = normalize(g.cameraPos.xyz - in.world);
          let nv = max(dot(n, v), 0.0);
          let fresnel = (0.02 + 0.98 * pow(1.0 - nv, 5.0)) * water.deep.w;

          // Reflection: planar mirror where it has content, environment elsewhere (and when the mirror is off).
          let r = reflect(-v, n);
          var reflection = ambientLight(r);
          if (g.ibl.z > 0.5) { reflection = textureSampleLevel(specularEnv, envSampler, rotateY(r, -g.ibl.w), 0.0).rgb * g.ibl.x; }
          if (water.ids.w == 1u) {
            let mirror = textureSampleLevel(reflectionTex, linearSampler, clamp(screen + n.xz * 0.025, vec2f(0.001), vec2f(0.999)), 0.0);
            reflection = mix(reflection, mirror.rgb, clamp(mirror.a, 0.0, 1.0));
          }

          // Refraction: thickness of water along the view ray from the scene depth behind the surface.
          let sceneZ = textureLoad(sceneDepth, vec2i(in.clip.xy), 0);
          let ndc = vec4f(screen.x * 2.0 - 1.0, 1.0 - screen.y * 2.0, sceneZ, 1.0);
          let behind = g.inverseViewProj * ndc;
          var thickness = distance(behind.xyz / behind.w, in.world);
          if (sceneZ <= 0.0) { thickness = 1000.0; } // reverse-Z: nothing behind
          let uv = clamp(screen + n.xz * 0.04 * clamp(thickness, 0.0, 1.0), vec2f(0.001), vec2f(0.999));
          let refractedScene = textureSampleLevel(sceneColor, linearSampler, uv, 0.0).rgb;
          let transmittance = exp(-thickness / water.shallow.w);
          let body = mix(water.deep.rgb, water.shallow.rgb, transmittance) * ambientLight(vec3f(0.0, 1.0, 0.0));
          let refracted = refractedScene * mix(water.shallow.rgb * 1.6, vec3f(1.0), transmittance) * transmittance + body * (1.0 - transmittance);

          // Sun glint from the first directional light, shadowed like the rest of the scene.
          var glint = vec3f(0.0);
          if (u32(g.params.z) > 0u && g.lights[0].position.w == 0.0) {
            let l = -g.lights[0].direction.xyz;
            let h = normalize(l + v);
            var visibility = 1.0;
            if (i32(g.params.w) == 0) { visibility = shadow(in.world, vec3f(0.0, 1.0, 0.0)); }
            glint = g.lights[0].color.rgb * pow(max(dot(n, h), 0.0), 900.0) * 6.0 * visibility * fresnel * 4.0;
          }

          // Foam on crests and along shallow edges, broken up by noise.
          let crestFoam = smoothstep(water.center.w, min(water.center.w + 0.2, 1.0), in.crest);
          let shoreFoam = 1.0 - smoothstep(0.0, 0.12, thickness);
          let mask = smoothstep(0.55, 0.8, noise(in.world.xz * 6.0 + g.wind.w * 0.3));
          let foam = clamp((crestFoam * 0.6 + shoreFoam * 0.8) * mask, 0.0, 1.0);

          var color = mix(refracted, reflection, fresnel) + glint;
          color = mix(color, vec3f(0.9) * ambientLight(vec3f(0.0, 1.0, 0.0)), foam * 0.85);
          return vec4f(color, 1.0);
        }
        """;
}
