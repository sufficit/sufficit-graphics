namespace Sufficit.Graphics.WebGpu;

internal static partial class WgslShaders
{
    private const string Fragment = """
        @group(1) @binding(0) var<uniform> m: Material;
        @group(1) @binding(1) var samp: sampler;
        @group(1) @binding(2) var baseTex: texture_2d<f32>;
        @group(1) @binding(3) var mrTex: texture_2d<f32>;
        @group(1) @binding(4) var normalTex: texture_2d<f32>;
        @group(1) @binding(5) var occTex: texture_2d<f32>;
        @group(1) @binding(6) var emisTex: texture_2d<f32>;

        const PI = 3.14159265;

        fn perturb(n: vec3f, p: vec3f, uv: vec2f, mapped: vec3f) -> vec3f {
          // Cotangent frame from screen derivatives: no TANGENT attribute needed.
          let dp1 = dpdx(p); let dp2 = dpdy(p); let duv1 = dpdx(uv); let duv2 = dpdy(uv);
          let dp2perp = cross(dp2, n); let dp1perp = cross(n, dp1);
          let t = dp2perp * duv1.x + dp1perp * duv2.x;
          let b = dp2perp * duv1.y + dp1perp * duv2.y;
          let scale = inverseSqrt(max(max(dot(t, t), dot(b, b)), 1e-20));
          // glTF V grows downwards while normal-map green points up: flip the bitangent.
          return normalize(mat3x3f(t * scale, -b * scale, n) * mapped);
        }

        fn shadow(world: vec3f, n: vec3f) -> f32 {
          if (g.shadowParams.w < 0.5) { return 1.0; }
          let p = g.shadowViewProj * vec4f(world + n * g.shadowParams.y, 1.0);
          let ndc = p.xyz / p.w;
          let uv = vec2f(ndc.x * 0.5 + 0.5, 0.5 - ndc.y * 0.5);
          if (any(uv < vec2f(0.0)) || any(uv > vec2f(1.0)) || ndc.z > 1.0) { return 1.0; }
          var sum = 0.0;
          for (var y = -1; y <= 1; y++) {
            for (var x = -1; x <= 1; x++) {
              sum += textureSampleCompareLevel(shadowMap, shadowSampler, uv + vec2f(f32(x), f32(y)) * g.shadowParams.z, ndc.z - g.shadowParams.x);
            }
          }
          return sum / 9.0;
        }

        fn brdf(n: vec3f, v: vec3f, l: vec3f, base: vec3f, metallic: f32, roughness: f32) -> vec3f {
          let h = normalize(l + v);
          let nl = max(dot(n, l), 0.0);
          let nv = max(abs(dot(n, v)), 1e-4);
          let nh = max(dot(n, h), 0.0);
          let vh = max(dot(v, h), 0.0);
          let a = roughness * roughness;
          let a2 = a * a;
          let f0 = mix(vec3f(0.04), base, metallic);
          let f = f0 + (1.0 - f0) * pow(1.0 - vh, 5.0);
          let d = a2 / (PI * pow(nh * nh * (a2 - 1.0) + 1.0, 2.0));
          let vis = 0.5 / max(nl * sqrt(nv * nv * (1.0 - a2) + a2) + nv * sqrt(nl * nl * (1.0 - a2) + a2), 1e-5);
          let diffuse = (1.0 - f) * (1.0 - metallic) * base / PI;
          // Babylon-compatible units: light intensity is radiance (no π factor on punctual lights).
          return (diffuse + f * d * vis) * nl;
        }

        fn rotateY(d: vec3f, angle: f32) -> vec3f {
          let c = cos(angle); let s = sin(angle);
          return vec3f(c * d.x + s * d.z, d.y, -s * d.x + c * d.z);
        }

        fn irradianceSH(n: vec3f) -> vec3f {
          let c = g.sh;
          return max(c[0].rgb * 0.282095 + c[1].rgb * (0.488603 * n.y) + c[2].rgb * (0.488603 * n.z) + c[3].rgb * (0.488603 * n.x)
            + c[4].rgb * (1.092548 * n.x * n.y) + c[5].rgb * (1.092548 * n.y * n.z) + c[6].rgb * (0.315392 * (3.0 * n.z * n.z - 1.0))
            + c[7].rgb * (1.092548 * n.x * n.z) + c[8].rgb * (0.546274 * (n.x * n.x - n.y * n.y)), vec3f(0.0));
        }

        // Split-sum IBL with multiple-scattering compensation (Fdez-Agüera 2019).
        fn ambientIbl(n: vec3f, v: vec3f, base: vec3f, metallic: f32, roughness: f32) -> vec3f {
          let nv = clamp(dot(n, v), 1e-4, 1.0);
          let f0 = mix(vec3f(0.04), base, metallic);
          let lut = textureSampleLevel(brdfLut, envSampler, vec2f(nv, roughness), 0.0).rg;
          let fr = max(vec3f(1.0 - roughness), f0) - f0;
          let ks = f0 + fr * pow(1.0 - nv, 5.0);
          let fssEss = ks * lut.x + lut.y;
          let ems = 1.0 - (lut.x + lut.y);
          let favg = f0 + (1.0 - f0) / 21.0;
          let fmsEms = ems * fssEss * favg / (1.0 - favg * ems);
          let diffuseColor = base * (1.0 - metallic);
          let kd = diffuseColor * (1.0 - fssEss - fmsEms);
          let r = rotateY(reflect(-v, n), -g.ibl.w);
          let specular = textureSampleLevel(specularEnv, envSampler, r, roughness * g.ibl.y).rgb;
          let irradiance = irradianceSH(rotateY(n, -g.ibl.w));
          return (fssEss * specular + (fmsEms + kd) * irradiance) * g.ibl.x;
        }

        @fragment fn fs(in: VOut, @builtin(front_facing) front: bool) -> @location(0) vec4f {
          let uvBase = vec2f(dot(m.uv0.xyz, vec3f(in.uv, 1.0)), dot(m.uv1.xyz, vec3f(in.uv, 1.0)));
          // Sample everything before any branch: derivatives need uniform control flow.
          let baseSample = textureSample(baseTex, samp, uvBase);
          let mrSample = textureSample(mrTex, samp, in.uv);
          let nSample = textureSample(normalTex, samp, in.uv).xyz * 2.0 - 1.0;
          let occSample = textureSample(occTex, samp, in.uv).r;
          let emSample = textureSample(emisTex, samp, in.uv).rgb;
          var n = normalize(in.normal);
          if (!front) { n = -n; }
          let mapped = perturb(n, in.world, in.uv, normalize(vec3f(nSample.xy * m.pbr.z, nSample.z)));
          let geometric = n;

          var base = m.baseColor * in.color;
          if (m.has.x > 0.5) { base = base * baseSample; }
          if (m.flags.x == 1.0 && base.a < m.flags.y) { discard; }
          // Planar reflection pass: drop everything below the mirror plane.
          if (dot(g.clipPlane, g.clipPlane) > 0.0 && dot(g.clipPlane.xyz, in.world) + g.clipPlane.w < 0.0) { discard; }
          if (m.flags.x == 0.0) { base.a = 1.0; }
          if (m.has.z > 0.5) { n = mapped; }

          var metallic = m.pbr.x;
          var roughness = m.pbr.y;
          if (m.has.y > 0.5) { roughness = roughness * mrSample.g; metallic = metallic * mrSample.b; }
          roughness = clamp(roughness, 0.04, 1.0);
          var emissive = m.emissive.rgb;
          if (m.has2.x > 0.5) { emissive = emissive * emSample; }

          var color = base.rgb;
          if (m.flags.z < 0.5) {
            let v = normalize(g.cameraPos.xyz - in.world);
            var direct = vec3f(0.0);
            let count = u32(g.params.z);
            for (var i = 0u; i < count; i++) {
              let light = g.lights[i];
              var l: vec3f;
              var radiance = light.color.rgb;
              if (light.position.w == 0.0) {
                l = -light.direction.xyz;
              } else {
                let toLight = light.position.xyz - in.world;
                let dist = length(toLight);
                l = toLight / max(dist, 1e-4);
                var attenuation = 1.0 / max(dist * dist, 1e-4);
                if (light.direction.w > 0.0) {
                  attenuation *= pow(clamp(1.0 - pow(dist / light.direction.w, 4.0), 0.0, 1.0), 2.0);
                }
                if (light.position.w == 2.0) {
                  attenuation *= smoothstep(light.cone.x, light.color.w, dot(light.direction.xyz, -l));
                }
                radiance *= attenuation;
              }
              var visibility = 1.0;
              if (i32(i) == i32(g.params.w)) { visibility = shadow(in.world, geometric); }
              direct += brdf(n, v, l, base.rgb, metallic, roughness) * radiance * visibility;
            }
            var ambient: vec3f;
            if (g.ibl.z > 0.5) {
              ambient = ambientIbl(n, v, base.rgb, metallic, roughness);
            } else {
              let hemi = mix(g.groundColor.rgb, g.skyColor.rgb, n.y * 0.5 + 0.5);
              ambient = hemi * base.rgb * (1.0 - metallic);
            }
            if (m.has.w > 0.5) { ambient = ambient * mix(1.0, occSample, m.pbr.w); }
            color = direct + ambient;
          }
          color = color + emissive;
          // Linear HDR out: exposure, tone mapping and sRGB encoding happen in the output pass.
          return vec4f(color, base.a);
        }
        """;
}
