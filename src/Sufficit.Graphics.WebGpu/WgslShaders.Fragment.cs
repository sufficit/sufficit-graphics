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
        // Set by the executor when MSAA is on: masked materials use alpha-to-coverage instead of a hard discard.
        override alphaToCoverage: bool = false;

        // Tangent frame for normal maps: the TANGENT attribute when the mesh has one, otherwise a cotangent frame from
        // screen derivatives of the normal map's UV. Columns: tangent, bitangent (+V in glTF terms), normal.
        fn tangentFrame(n: vec3f, p: vec3f, uv: vec2f, tangent: vec4f, front: bool) -> mat3x3f {
          let dp1 = dpdx(p); let dp2 = dpdy(p); let duv1 = dpdx(uv); let duv2 = dpdy(uv);
          if (tangent.w != 0.0 && dot(tangent.xyz, tangent.xyz) > 1e-12) {
            var t = normalize(tangent.xyz - n * dot(n, tangent.xyz));
            var b = cross(n, t) * tangent.w;
            if (!front) { t = -t; b = -b; } // n is already flipped for back faces
            return mat3x3f(t, b, n);
          }
          let dp2perp = cross(dp2, n); let dp1perp = cross(n, dp1);
          let t = dp2perp * duv1.x + dp1perp * duv2.x;
          let b = dp2perp * duv1.y + dp1perp * duv2.y;
          let scale = inverseSqrt(max(max(dot(t, t), dot(b, b)), 1e-20));
          // glTF V grows downwards while normal-map green points up: flip the bitangent.
          return mat3x3f(t * scale, -b * scale, n);
        }

        fn brdf(n: vec3f, v: vec3f, l: vec3f, diffuseColor: vec3f, f0: vec3f, f90: f32, roughness: f32) -> vec3f {
          let h = normalize(l + v);
          let nl = max(dot(n, l), 0.0);
          let nv = max(abs(dot(n, v)), 1e-4);
          let nh = max(dot(n, h), 0.0);
          let vh = max(dot(v, h), 0.0);
          let a = roughness * roughness;
          let a2 = a * a;
          let f = fresnel(f0, f90, vh);
          let d = a2 / (PI * pow(nh * nh * (a2 - 1.0) + 1.0, 2.0));
          let vis = 0.5 / max(nl * sqrt(nv * nv * (1.0 - a2) + a2) + nv * sqrt(nl * nl * (1.0 - a2) + a2), 1e-5);
          let diffuse = (1.0 - f) * diffuseColor / PI;
          // Babylon-compatible units: light intensity is radiance (no π factor on punctual lights).
          return (diffuse + f * d * vis) * nl;
        }

        // Split-sum IBL with multiple-scattering compensation (Fdez-Agüera 2019).
        fn ambientIbl(n: vec3f, v: vec3f, diffuseColor: vec3f, f0: vec3f, f90: f32, roughness: f32) -> vec3f {
          let nv = clamp(dot(n, v), 1e-4, 1.0);
          let lut = textureSampleLevel(brdfLut, envSampler, vec2f(nv, roughness), 0.0).rg;
          let fr = max(vec3f(1.0 - roughness), f0) - f0;
          let ks = f0 + fr * pow(1.0 - nv, 5.0);
          let fssEss = ks * lut.x + lut.y * f90;
          let ems = 1.0 - (lut.x + lut.y);
          let favg = f0 + (1.0 - f0) / 21.0;
          let fmsEms = ems * fssEss * favg / (1.0 - favg * ems);
          let kd = diffuseColor * (1.0 - fssEss - fmsEms);
          let r = rotateY(reflect(-v, n), -g.ibl.w);
          // Mip from perceptual roughness; below the shading clamp (0.04) mirrors stay on the sharpest mip.
          let specular = textureSampleLevel(specularEnv, envSampler, r, max(roughness - 0.04, 0.0) / 0.96 * g.ibl.y).rgb;
          let irradiance = irradianceSH(rotateY(n, -g.ibl.w));
          return (fssEss * specular + (fmsEms + kd) * irradiance) * g.ibl.x;
        }

        @fragment fn fs(in: VOut, @builtin(front_facing) front: bool) -> @location(0) vec4f {
          // Each slot has its own UV set and transform. Sample everything before any branch: derivatives need uniform
          // control flow.
          let uvNormal = slotUv(2u, in.uv);
          let baseSample = textureSample(baseTex, samp, slotUv(0u, in.uv));
          let mrSample = textureSample(mrTex, samp, slotUv(1u, in.uv));
          let nSample = textureSample(normalTex, samp, uvNormal).xyz * 2.0 - 1.0;
          let occSample = textureSample(occTex, samp, slotUv(3u, in.uv)).r;
          let emSample = textureSample(emisTex, samp, slotUv(4u, in.uv)).rgb;
          let transmissionSample = extSample(5u, in.uv).r;
          let thicknessSample = extSample(6u, in.uv).g;
          let specularSample = extSample(7u, in.uv).a;
          let specularColorSample = extSample(8u, in.uv).rgb;
          let coatSample = extSample(9u, in.uv).r;
          let coatRoughnessSample = extSample(10u, in.uv).g;
          let coatNormalSample = extSample(11u, in.uv).xyz * 2.0 - 1.0;
          let sheenColorSample = extSample(12u, in.uv).rgb;
          let sheenRoughnessSample = extSample(13u, in.uv).a;
          let glossinessSample = extSample(17u, in.uv).a;
          var n = normalize(in.normal);
          if (!front) { n = -n; }
          let tbn = tangentFrame(n, in.world, uvNormal, in.tangent, front);
          let mapped = normalize(tbn * normalize(vec3f(nSample.xy * m.pbr.z, nSample.z)));
          let geometric = n;
          // The clear coat has its own normal map; without one it follows the geometry, not the base normal map.
          var coatN = geometric;
          if (hasExt(11u)) { coatN = normalize(tbn * normalize(vec3f(coatNormalSample.xy * m.coatNormal.x, coatNormalSample.z))); }
          // Screen-space variation of the geometric normal, for specular anti-aliasing (uniform control flow here).
          let dndx = dpdx(geometric);
          let dndy = dpdy(geometric);

          var base = m.baseColor * in.color;
          if (m.has.x > 0.5) { base = base * baseSample; }
          let alphaWidth = max(fwidth(base.a), 1e-4);
          if (m.flags.x == 1.0) {
            if (alphaToCoverage) {
              // Sharpen alpha around the cutoff so coverage gives smooth, stable foliage edges.
              base.a = clamp((base.a - m.flags.y) / alphaWidth + 0.5, 0.0, 1.0);
            } else if (base.a < m.flags.y) {
              discard;
            }
          }
          // Planar reflection pass: drop everything below the mirror plane.
          if (dot(g.clipPlane, g.clipPlane) > 0.0 && dot(g.clipPlane.xyz, in.world) + g.clipPlane.w < 0.0) { discard; }
          if (m.flags.x == 0.0) { base.a = 1.0; }
          if (m.flags.x == 1.0 && !alphaToCoverage) { base.a = 1.0; }
          if (m.has.z > 0.5) { n = mapped; }

          var metallic = m.pbr.x;
          var roughness = m.pbr.y;
          if (m.has.y > 0.5) { roughness = roughness * mrSample.g; metallic = metallic * mrSample.b; }
          // Specular-glossiness materials: roughness factor holds 1 - glossiness factor.
          if (hasExt(17u)) { roughness = 1.0 - (1.0 - m.pbr.y) * glossinessSample; }
          // Rain: porous upward faces darken and turn glossy with the scene wetness (water film in the pores).
          let wet = g.weather.y * m.has2.y * smoothstep(0.2, 0.9, n.y);
          base = vec4f(base.rgb * mix(1.0, 0.45, wet), base.a);
          roughness = mix(roughness, 0.08, wet * 0.85);
          // Geometric specular anti-aliasing (Tokuyoshi and Kaplanyan): widen the GGX lobe by the normal variance in the
          // pixel footprint, so highlights on small or curved geometry stop sparkling.
          let variance = 0.25 * (dot(dndx, dndx) + dot(dndy, dndy));
          let alpha2 = clamp(pow(roughness, 4.0) + min(2.0 * variance, 0.18), 0.0, 1.0);
          roughness = clamp(sqrt(sqrt(alpha2)), 0.04, 1.0);
          var emissive = m.emissive.rgb;
          if (m.has2.x > 0.5) { emissive = emissive * emSample; }

          // KHR_materials_ior / specular: dielectric F0 and F90; metals keep their base colour as F0.
          let ior = m.clearcoat.z;
          let specularFactor = m.clearcoat.w * specularSample;
          let dielectric = min(vec3f(pow((ior - 1.0) / (ior + 1.0), 2.0)) * m.specular.rgb * specularColorSample, vec3f(1.0)) * specularFactor;
          let f0 = mix(dielectric, base.rgb, metallic);
          let f90 = mix(specularFactor, 1.0, metallic);
          let diffuseColor = base.rgb * (1.0 - metallic);
          let sheenColor = m.sheen.rgb * sheenColorSample;
          let sheenRoughness = m.sheen.w * sheenRoughnessSample;
          let sheenScale = 1.0 - max(sheenColor.r, max(sheenColor.g, sheenColor.b)) * 0.157;
          let coat = m.clearcoat.x * coatSample;
          let coatRoughness = clamp(m.clearcoat.y * coatRoughnessSample, 0.04, 1.0);

          var color = base.rgb;
          if (m.flags.z < 0.5) {
            let v = normalize(g.cameraPos.xyz - in.world);
            let coatFresnel = coat * fresnel(vec3f(0.04), 1.0, dot(coatN, v)).x;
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
              let visibility = lightShadow(i, in.world, geometric, true);
              var layered = brdf(n, v, l, diffuseColor, f0, f90, roughness) * sheenScale + sheenLobe(n, v, l, sheenColor, sheenRoughness);
              layered = layered * (1.0 - coatFresnel) + vec3f(coat * 0.04 * ggxSpecular(coatN, v, l, coatRoughness));
              direct += layered * radiance * visibility;
            }
            var ambient: vec3f;
            if (g.ibl.z > 0.5) {
              ambient = ambientIbl(n, v, diffuseColor, f0, f90, roughness) * sheenScale;
              let irradiance = irradianceSH(rotateY(n, -g.ibl.w)) * g.ibl.x;
              ambient += sheenColor * irradiance * 0.3;
              let coatReflection = textureSampleLevel(specularEnv, envSampler, rotateY(reflect(-v, coatN), -g.ibl.w), coatRoughness * g.ibl.y).rgb;
              ambient = ambient * (1.0 - coatFresnel) + coatReflection * coatFresnel * g.ibl.x;
            } else {
              let hemi = mix(g.groundColor.rgb, g.skyColor.rgb, n.y * 0.5 + 0.5);
              ambient = hemi * diffuseColor;
            }
            if (m.has.w > 0.5) { ambient = ambient * mix(1.0, occSample, m.pbr.w); }
            color = direct + ambient;
            // KHR_materials_transmission / volume: replace the diffuse share by the refracted opaque scene.
            let transmission = m.specular.w * transmissionSample;
            if (transmission > 0.0) {
              let throughSurface = transmitted(in.world, n, v, ior, m.has2.z * thicknessSample * in.scale, base.rgb, m.volume);
              let reflectance = fresnel(f0, f90, dot(n, v));
              // Transmission replaces the blend of the surface itself; a blended material's alpha still cuts holes.
              color = mix(color, throughSurface * (1.0 - reflectance) + color * reflectance, transmission * (1.0 - metallic));
            }
          }
          color = color + emissive;
          // Linear HDR out: exposure, tone mapping and sRGB encoding happen in the output pass.
          return vec4f(color, base.a);
        }
        """;
}
