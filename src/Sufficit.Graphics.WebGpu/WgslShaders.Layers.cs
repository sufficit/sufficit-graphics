namespace Sufficit.Graphics.WebGpu;

internal static partial class WgslShaders
{
    // KHR material layers: clear coat (GGX, F0 0.04), sheen (Charlie distribution, Neubelt visibility) and transmission.
    private const string Layers = """
        // Light projection of the current shadow pass (cascade, spot or point-light face), at a dynamic offset.
        @group(2) @binding(0) var<uniform> shadowPass: mat4x4f;

        @vertex fn vsShadow(v: VIn) -> @builtin(position) vec4f {
          return shadowPass * deform(v, objects[instances[v.instance]])[0];
        }

        // Shadow pass for alpha-masked casters: cut the silhouette with the base colour alpha.
        struct MaskedShadowOut { @builtin(position) clip: vec4f, @location(0) uv: vec4f };

        @vertex fn vsShadowMasked(v: VIn) -> MaskedShadowOut {
          var out: MaskedShadowOut;
          out.clip = shadowPass * deform(v, objects[instances[v.instance]])[0];
          out.uv = v.uv;
          return out;
        }

        @fragment fn fsShadowMasked(in: MaskedShadowOut) {
          let uvBase = slotUv(0u, in.uv);
          var alpha = m.baseColor.a;
          let sampled = textureSample(baseTex, samp, uvBase).a;
          if (m.has.x > 0.5) { alpha *= sampled; }
          if (alpha < m.flags.y) { discard; }
        }

        // UV of a material texture slot: the slot's UV set, then its KHR_texture_transform.
        fn slotUv(slot: u32, uv: vec4f) -> vec2f {
          let s = m.slots[slot];
          let uvSet = select(uv.xy, uv.zw, s.u.w > 0.5);
          return vec2f(dot(s.u.xyz, vec3f(uvSet, 1.0)), dot(s.v.xyz, vec3f(uvSet, 1.0)));
        }

        fn fresnel(f0: vec3f, f90: f32, cosine: f32) -> vec3f { return f0 + (vec3f(f90) - f0) * pow(1.0 - clamp(cosine, 0.0, 1.0), 5.0); }

        fn ggxSpecular(n: vec3f, v: vec3f, l: vec3f, roughness: f32) -> f32 {
          let h = normalize(l + v);
          let nl = max(dot(n, l), 0.0);
          let nv = max(abs(dot(n, v)), 1e-4);
          let nh = max(dot(n, h), 0.0);
          let a = max(roughness * roughness, 1e-3);
          let a2 = a * a;
          let d = a2 / (PI * pow(nh * nh * (a2 - 1.0) + 1.0, 2.0));
          let vis = 0.5 / max(nl * sqrt(nv * nv * (1.0 - a2) + a2) + nv * sqrt(nl * nl * (1.0 - a2) + a2), 1e-5);
          return d * vis * nl;
        }

        fn sheenLobe(n: vec3f, v: vec3f, l: vec3f, color: vec3f, roughness: f32) -> vec3f {
          let h = normalize(l + v);
          let nl = max(dot(n, l), 0.0);
          let nv = max(abs(dot(n, v)), 1e-4);
          let nh = max(dot(n, h), 0.0);
          let alpha = max(roughness * roughness, 0.0064);
          let sin2 = max(1.0 - nh * nh, 0.0078125);
          let d = (2.0 + 1.0 / alpha) * pow(sin2, 0.5 / alpha) / (2.0 * PI);
          let vis = 1.0 / (4.0 * (nl + nv - nl * nv));
          return color * d * vis * nl;
        }

        // Light leaving the back of a transmissive surface: the opaque scene behind it, seen along the refracted ray
        // through the volume's thickness, tinted by the base colour and Beer attenuation. Dispersion (KHR_materials_dispersion)
        // refracts red, green and blue with their own index of refraction; rough surfaces read a blurrier mip of the scene.
        fn transmitted(world: vec3f, n: vec3f, v: vec3f, ior: f32, thickness: f32, base: vec3f, attenuation: vec4f, dispersion: f32,
            roughness: f32) -> vec3f {
          // As in the glTF Sample Viewer: the blur grows with roughness and vanishes for an index of refraction of 1; with
          // dispersion each channel uses its own index for both the ray and the blur.
          let levels = log2(f32(textureDimensions(opaqueScene).x)) * roughness;
          var behind: vec3f;
          if (dispersion > 0.0 && thickness > 0.0) {
            let spread = (ior - 1.0) * 0.025 * dispersion;
            let iors = vec3f(ior - spread, ior, ior + spread);
            let lods = levels * clamp(iors * 2.0 - 2.0, vec3f(0.0), vec3f(1.0));
            behind = vec3f(refractedScene(world, n, v, iors.x, thickness, lods.x).r, refractedScene(world, n, v, iors.y, thickness, lods.y).g,
              refractedScene(world, n, v, iors.z, thickness, lods.z).b);
          } else {
            behind = refractedScene(world, n, v, ior, thickness, levels * clamp(ior * 2.0 - 2.0, 0.0, 1.0));
          }
          if (attenuation.w < 1e20 && thickness > 0.0) {
            behind *= pow(max(attenuation.rgb, vec3f(1e-4)), vec3f(thickness / max(attenuation.w, 1e-4)));
          }
          return behind * base;
        }

        // The opaque scene where the refracted ray leaves the volume.
        fn refractedScene(world: vec3f, n: vec3f, v: vec3f, ior: f32, thickness: f32, lod: f32) -> vec3f {
          let refracted = refract(-v, n, 1.0 / max(ior, 1.0));
          let exit = world + refracted * thickness;
          let clip = g.viewProj * vec4f(exit, 1.0);
          let uv = clamp(vec2f(clip.x / clip.w * 0.5 + 0.5, 0.5 - clip.y / clip.w * 0.5), vec2f(0.001), vec2f(0.999));
          return textureSampleLevel(opaqueScene, envSampler, uv, lod).rgb;
        }

        """;
}
