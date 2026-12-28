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

        // Shading inputs of a surface point, shared by every light.
        struct Surface {
          n: vec3f, coatN: vec3f, v: vec3f, diffuseColor: vec3f, f0: vec3f, f90: f32, roughness: f32, lobe: Lobe,
          sheenColor: vec3f, sheenRoughness: f32, sheenScale: f32, coatFresnel: f32, coat: f32, coatRoughness: f32,
          // KHR_materials_diffuse_transmission: colour of the Lambertian BTDF, already weighted by the factor, the dielectric
          // share and the transmittance at the view angle (zero without the extension).
          through: vec3f,
        };

        // Light reflected towards the viewer from one light ([0] direction to the light, [1] incident radiance).
        fn shade(s: Surface, light: array<vec3f, 2>, visibility: vec3f) -> vec3f {
          let l = light[0];
          var layered = brdf(s.n, s.v, l, s.diffuseColor, s.f0, s.f90, s.roughness, s.lobe);
          if (feature(F_SHEEN)) { layered = layered * s.sheenScale + sheenLobe(s.n, s.v, l, s.sheenColor, s.sheenRoughness); }
          // Light from behind crosses a diffusely transmitting surface (thin leaves, paper, porcelain) as a Lambertian BTDF.
          if (feature(F_DIFFUSE_TRANSMISSION)) { layered += s.through * (max(-dot(s.n, l), 0.0) / PI * s.sheenScale); }
          if (feature(F_CLEARCOAT)) {
            layered = layered * (1.0 - s.coatFresnel) + vec3f(s.coat * 0.04 * ggxSpecular(s.coatN, s.v, l, s.coatRoughness));
          }
          return layered * light[1] * visibility;
        }

        // Whether light from direction l can add anything to the surface: every reflected lobe carries dot(n, l), the clear
        // coat its own normal's, and a translucent surface also takes light from behind. Elsewhere the shadow lookup is skipped.
        fn reaches(s: Surface, l: vec3f, translucent: bool) -> bool {
          return translucent || dot(s.n, l) > 0.0 || (feature(F_CLEARCOAT) && s.coat > 0.0 && dot(s.coatN, l) > 0.0);
        }

        @fragment fn fs(in: VOut, @builtin(front_facing) front: bool) -> @location(0) vec4f {
          // Keep UV derivatives before the discard paths. The core map guards use pipeline constants and a material uniform.
          let uvNormal = slotUv(2u, in.uv);
          // Layered terrain repurposes the core map slots (MaterialBlock.TerrainSlot). Legacy capture keys also keep the reads.
          let allCoreMaps = !feature(F_CORE_MAP_SPECIALIZATION) || (feature(F_TERRAIN) && m.terrain[0].x > 0.5);
          // Terrain without height blending reads its splat first and skips the base colours of layers that weigh nothing here.
          let sheenColorTexel = extSampleTerrainSplat(12u, in.uv);
          let sparseLayers = feature(F_TERRAIN) && m.terrain[0].x > 0.5 && (!feature(F_TERRAIN_HEIGHT) || m.terrain[0].y <= 0.0);
          let coreMaps = allCoreMaps && !sparseLayers;
          var baseSample = vec4f(1.0);
          if (coreMaps || feature(F_BASE_COLOR_MAP)) { baseSample = textureSample(baseTex, samp, slotUv(0u, in.uv)); }
          var mrSample = vec4f(1.0);
          if (coreMaps || feature(F_METALLIC_ROUGHNESS_MAP)) { mrSample = textureSample(mrTex, samp, slotUv(1u, in.uv)); }
          var normalTexel = vec4f(0.5, 0.5, 1.0, 1.0);
          if (coreMaps || feature(F_NORMAL_MAP)) { normalTexel = textureSample(normalTex, samp, uvNormal); }
          var occTexel = vec4f(1.0);
          if (coreMaps || feature(F_OCCLUSION_MAP)) { occTexel = textureSample(occTex, samp, slotUv(3u, in.uv)); }
          if (sparseLayers) {
            let weight = select(vec4f(1.0, 0.0, 0.0, 0.0), sheenColorTexel, m.terrain[0].z > 0.5);
            baseSample = terrainTexel(baseTex, slotUv(0u, in.uv), weight.x);
            mrSample = terrainTexel(mrTex, slotUv(1u, in.uv), weight.y);
            normalTexel = terrainTexel(normalTex, uvNormal, weight.z);
            occTexel = terrainTexel(occTex, slotUv(3u, in.uv), weight.w);
          }
          let nSample = normalTexel.xyz * 2.0 - 1.0;
          let occSample = occTexel.r;
          var emTexel = vec4f(1.0);
          if ((!feature(F_TERRAIN) || feature(F_TERRAIN_NORMALS)) && (allCoreMaps || feature(F_EMISSIVE_MAP))) {
            emTexel = textureSample(emisTex, samp, slotUv(4u, in.uv));
          }
          let emSample = emTexel.rgb;
          let transmissionTexel = extSampleTerrainNormal(5u, in.uv);
          let transmissionSample = transmissionTexel.r;
          let thicknessTexel = extSampleTerrainNormal(6u, in.uv);
          let thicknessSample = thicknessTexel.g;
          let specularSample = extSample(7u, in.uv).a;
          let specularColorSample = extSample(8u, in.uv).rgb;
          let coatTexel = extSampleTerrainNormal(9u, in.uv);
          let coatSample = coatTexel.r;
          let coatRoughnessSample = extSample(10u, in.uv).g;
          let coatNormalSample = extSample(11u, in.uv).xyz * 2.0 - 1.0;
          let sheenColorSample = sheenColorTexel.rgb;
          let sheenRoughnessSample = extSample(13u, in.uv).a;
          let glossinessSample = extSample(17u, in.uv).a;
          let iridescenceSample = extSample(14u, in.uv).r;
          let filmSample = extSample(15u, in.uv).g;
          let anisotropySample = extSample(16u, in.uv).rgb;
          let diffuseThroughSample = extSample(18u, in.uv).a;
          let diffuseThroughColorSample = extSample(19u, in.uv).rgb;
          var n = normalize(in.normal);
          if (!front) { n = -n; }
          let tbn = tangentFrame(n, in.world, uvNormal, in.tangent, front);
          let mapped = normalize(tbn * normalize(vec3f(nSample.xy * m.pbr.z, nSample.z)));
          let geometric = n;
          // The clear coat has its own normal map; without one it follows the geometry, not the base normal map.
          var coatN = geometric;
          if (hasExt(11u)) { coatN = normalize(tbn * normalize(vec3f(coatNormalSample.xy * m.misc.x, coatNormalSample.z))); }
          // KHR_materials_anisotropy: direction in tangent space (texture RG, rotated), strength (factor times B).
          var lobe: Lobe;
          var direction = vec2f(1.0, 0.0);
          var anisotropy = m.anisotropy.x;
          if (hasExt(16u)) { direction = anisotropySample.rg * 2.0 - 1.0; anisotropy *= anisotropySample.b; }
          direction = vec2f(m.anisotropy.y * direction.x - m.anisotropy.z * direction.y, m.anisotropy.z * direction.x + m.anisotropy.y * direction.y);
          lobe.t = normalize(tbn * vec3f(direction, 0.0));
          lobe.b = cross(geometric, lobe.t);
          lobe.aniso = select(0.0, clamp(anisotropy, 0.0, 1.0), feature(F_ANISOTROPY));
          // Screen-space variation of the geometric normal, for specular anti-aliasing (uniform control flow here).
          let dndx = dpdx(geometric);
          let dndy = dpdy(geometric);
          let wireWidth = fwidth(in.bary);

          var base = m.baseColor * in.color;
          if (m.has.x > 0.5) { base = base * baseSample; }
          let alphaWidth = max(fwidth(base.a), 1e-4);
          if (feature(F_MASK) && m.flags.x == 1.0) {
            if (alphaToCoverage) {
              // Sharpen alpha around the cutoff so coverage gives smooth, stable foliage edges.
              base.a = clamp((base.a - m.flags.y) / alphaWidth + 0.5, 0.0, 1.0);
            } else if (base.a < m.flags.y) {
              discard;
            }
          }
          // Planar reflection pass: drop everything below the mirror plane.
          if (feature(F_CLIP_PLANE) && dot(g.clipPlane, g.clipPlane) > 0.0 && dot(g.clipPlane.xyz, in.world) + g.clipPlane.w < 0.0) { discard; }
          if (m.flags.x == 0.0) { base.a = 1.0; }
          if (m.flags.x == 1.0 && !alphaToCoverage) { base.a = 1.0; }
          if (m.has.z > 0.5) { n = mapped; }

          var metallic = m.pbr.x;
          var roughness = m.pbr.y;
          if (m.has.y > 0.5) { roughness = roughness * mrSample.g; metallic = metallic * mrSample.b; }
          // Specular-glossiness materials: roughness factor holds 1 - glossiness factor.
          if (hasExt(17u)) { roughness = 1.0 - (1.0 - m.pbr.y) * glossinessSample; }
          // Layered terrain (C30): the blend replaces base colour, normal, metallic and roughness (its "has" flags are zero).
          if (feature(F_TERRAIN) && m.terrain[0].x > 0.5) {
            let t = terrainBlend(baseSample, mrSample, normalTexel, occTexel, emTexel, transmissionTexel, thicknessTexel, coatTexel, sheenColorTexel);
            base = vec4f(base.rgb * t.albedo, base.a);
            if (feature(F_TERRAIN_NORMALS)) { n = normalize(tbn * t.normal); }
            metallic = t.metallic;
            roughness = t.roughness;
          }
          let materialRoughness = roughness;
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
          // KHR_materials_diffuse_transmission takes its share of the diffuse lobe; specular transmission overrides it.
          let diffuseThrough = select(0.0, m.diffuseTransmission.w * diffuseThroughSample, feature(F_DIFFUSE_TRANSMISSION));
          let diffuseColor = base.rgb * (1.0 - metallic) * (1.0 - diffuseThrough);
          let sheenColor = select(vec3f(0.0), m.sheen.rgb * sheenColorSample, feature(F_SHEEN));
          let sheenRoughness = m.sheen.w * sheenRoughnessSample;
          let sheenScale = 1.0 - max(sheenColor.r, max(sheenColor.g, sheenColor.b)) * 0.157;
          let coat = select(0.0, m.clearcoat.x * coatSample, feature(F_CLEARCOAT));
          let coatRoughness = clamp(m.clearcoat.y * coatRoughnessSample, 0.04, 1.0);

          // SceneLighting.DebugView: channel and geometry views (1 to 12, 15, 16) replace the shading; 13 and 14 come below.
          let view = u32(g.debug.x);
          if (feature(F_DEBUG_VIEWS) && view != 0u && view != 13u && view != 14u) {
            // Wireframe and overdraw keep cut-outs: alpha-to-coverage still reads the alpha.
            let coverage = select(1.0, base.a, alphaToCoverage);
            if (view == 17u) { return vec4f(debugWire(in.bary, wireWidth, geometric, in.world), coverage); }
            if (view == 18u) { return vec4f(1.0, 0.0, 0.0, coverage); }
            let occlusion = select(1.0, mix(1.0, occSample, m.pbr.w), m.has.w > 0.5);
            let value = debugChannel(view, base, metallic, materialRoughness, occlusion, emissive, n, geometric, tbn, in.uv, in.world);
            return vec4f(value, select(base.a, 1.0, view == 2u));
          }

          var color = base.rgb;
          if (m.flags.z < 0.5) {
            let v = normalize(g.cameraPos.xyz - in.world);
            var coatFresnel = 0.0;
            if (feature(F_CLEARCOAT)) { coatFresnel = coat * fresnel(vec3f(0.04), 1.0, dot(coatN, v)).x; }
            // KHR_materials_iridescence: thin-film Fresnel at the view angle, weighted by the iridescence strength.
            let film = m.iridescence.x * iridescenceSample;
            if (feature(F_IRIDESCENCE) && film > 0.0) {
              let thickness = mix(m.iridescence.z, m.iridescence.w, filmSample);
              lobe.irid = vec4f(iridescence(1.0, m.iridescence.y, clamp(dot(n, v), 1e-4, 1.0), thickness, f0), film);
            }
            var direct = vec3f(0.0);
            // The transmitted light leaves through the front face: weight it by the dielectric transmittance at the view
            // angle (as the glTF Sample Viewer does), and by the volume's attenuation through its thickness.
            var through = vec3f(0.0);
            if (feature(F_DIFFUSE_TRANSMISSION) && diffuseThrough > 0.0) {
              through = m.diffuseTransmission.rgb * diffuseThroughColorSample * diffuseThrough * (1.0 - metallic)
                * (1.0 - m.specular.w * transmissionSample) * (vec3f(1.0) - fresnel(dielectric, specularFactor, dot(n, v)));
              let thickness = m.has2.z * thicknessSample * in.scale;
              if (m.volume.w < 1e29 && thickness > 0.0) { through *= pow(m.volume.rgb, vec3f(thickness / m.volume.w)); }
            }
            let surface = Surface(n, coatN, v, diffuseColor, f0, f90, roughness, lobe, sheenColor, sheenRoughness, sheenScale, coatFresnel, coat,
              coatRoughness, through);
            // A backlit translucent point looks up its shadow from the lit side.
            let translucent = feature(F_DIFFUSE_TRANSMISSION) && diffuseThrough > 0.0;
            // Directional lights from the globals, then the local lights of this point's cluster. Transmissive casters tint
            // the light reaching other surfaces (a transmissive surface is not tinted by itself).
            let tinted = m.specular.w <= 0.0;
            let count = u32(g.params.z);
            for (var i = 0u; i < count; i++) {
              let light = incident(g.lights[i], in.world, 1e-4);
              if (!reaches(surface, light[0], translucent)) { continue; }
              let side = select(geometric, -geometric, translucent && dot(geometric, light[0]) < 0.0);
              direct += shade(surface, light, lightVisibility(i, in.world, side, tinted));
            }
            var range = vec3u(0u);
            if (feature(F_LOCAL_LIGHTS)) { range = localRange(in.world); }
            for (var k = 0u; feature(F_LOCAL_LIGHTS) && k < range.y; k++) {
              let light = localLight(range, k);
              let arriving = incident(light, in.world, 1e-4);
              if (!reaches(surface, arriving[0], translucent)) { continue; }
              let side = select(geometric, -geometric, translucent && dot(geometric, arriving[0]) < 0.0);
              direct += shade(surface, arriving, localVisibility(light, in.world, side, tinted));
            }
            var ambient: vec3f;
            if (g.ibl.z > 0.5) {
              ambient = ambientIbl(n, v, diffuseColor, f0, f90, roughness, lobe) * sheenScale;
              if (feature(F_SHEEN)) { ambient += sheenColor * irradianceIbl(rotateY(n, -g.ibl.w)) * g.ibl.x * 0.3; }
              if (translucent) { ambient += through * irradianceIbl(rotateY(-n, -g.ibl.w)) * g.ibl.x * sheenScale; }
              if (feature(F_CLEARCOAT)) {
                let coatReflection = textureSampleLevel(specularEnv, envSampler, rotateY(reflect(-v, coatN), -g.ibl.w), coatRoughness * g.ibl.y).rgb;
                ambient = ambient * (1.0 - coatFresnel) + coatReflection * coatFresnel * g.ibl.x;
              }
            } else {
              let hemi = mix(g.groundColor.rgb, g.skyColor.rgb, n.y * 0.5 + 0.5);
              ambient = hemi * diffuseColor + through * mix(g.groundColor.rgb, g.skyColor.rgb, 0.5 - n.y * 0.5);
            }
            if (m.has.w > 0.5) { ambient = ambient * mix(1.0, occSample, m.pbr.w); }
            color = direct + ambient;
            // KHR_materials_transmission / volume: replace the diffuse share by the refracted opaque scene.
            let transmission = m.specular.w * transmissionSample;
            if (feature(F_TRANSMISSION) && transmission > 0.0) {
              let throughSurface = transmitted(in.world, n, v, ior, m.has2.z * thicknessSample * in.scale, base.rgb, m.volume, m.misc.y,
                roughness);
              let reflectance = fresnel(f0, f90, dot(n, v));
              // Transmission replaces the blend of the surface itself; a blended material's alpha still cuts holes.
              color = mix(color, throughSurface * (1.0 - reflectance) + color * reflectance, transmission * (1.0 - metallic));
            }
            if (view == 13u) { return vec4f(direct, base.a); }
            if (view == 14u) { return vec4f(ambient, base.a); }
          }
          color = color + emissive;
          // Linear HDR out: exposure, tone mapping and sRGB encoding happen in the output pass.
          return vec4f(color, base.a);
        }
        """;
}
