namespace Sufficit.Graphics.WebGpu;

internal static partial class WgslShaders
{
    // Base specular lobe: GGX (isotropic or KHR_materials_anisotropy) with the Fresnel term blended toward the thin-film
    // Fresnel of KHR_materials_iridescence, for punctual lights and image-based lighting.
    private const string Brdf = """
        // irid: thin-film Fresnel (rgb) and its weight; t and b: anisotropy direction and bitangent; aniso: strength.
        struct Lobe { irid: vec4f, t: vec3f, aniso: f32, b: vec3f };

        fn brdf(n: vec3f, v: vec3f, l: vec3f, diffuseColor: vec3f, f0: vec3f, f90: f32, roughness: f32, lobe: Lobe) -> vec3f {
          let h = normalize(l + v);
          let nl = max(dot(n, l), 0.0);
          let nv = max(abs(dot(n, v)), 1e-4);
          let nh = max(dot(n, h), 0.0);
          let vh = max(dot(v, h), 0.0);
          let a = roughness * roughness;
          let f = mix(fresnel(f0, f90, vh), lobe.irid.rgb, lobe.irid.w);
          var specular: f32;
          if (feature(F_ANISOTROPY) && lobe.aniso > 0.0) {
            // Anisotropic GGX (Kulla and Conty): the roughness grows along the direction with the strength squared.
            let at = mix(a, 1.0, lobe.aniso * lobe.aniso);
            let ab = clamp(a, 0.001, 1.0);
            let ab2 = at * ab;
            let fh = vec3f(ab * dot(lobe.t, h), at * dot(lobe.b, h), ab2 * nh);
            let w2 = ab2 / dot(fh, fh);
            let d = ab2 * w2 * w2 / PI;
            let gv = nl * length(vec3f(at * dot(lobe.t, v), ab * dot(lobe.b, v), nv));
            let gl = nv * length(vec3f(at * dot(lobe.t, l), ab * dot(lobe.b, l), nl));
            specular = d * clamp(0.5 / max(gv + gl, 1e-5), 0.0, 1.0);
          } else {
            let a2 = a * a;
            let d = a2 / (PI * pow(nh * nh * (a2 - 1.0) + 1.0, 2.0));
            let vis = 0.5 / max(nl * sqrt(nv * nv * (1.0 - a2) + a2) + nv * sqrt(nl * nl * (1.0 - a2) + a2), 1e-5);
            specular = d * vis;
          }
          let diffuse = (1.0 - f) * diffuseColor / PI;
          // Babylon-compatible units: light intensity is radiance (no π factor on punctual lights).
          return (diffuse + f * specular) * nl;
        }

        // Split-sum IBL with multiple-scattering compensation (Fdez-Agüera 2019). Anisotropic surfaces look up the
        // environment along a normal bent toward the anisotropy direction.
        fn ambientIbl(n: vec3f, v: vec3f, diffuseColor: vec3f, f0: vec3f, f90: f32, roughness: f32, lobe: Lobe) -> vec3f {
          let nv = clamp(dot(n, v), 1e-4, 1.0);
          let lut = textureSampleLevel(brdfLut, envSampler, vec2f(nv, roughness), 0.0).rg;
          // The roughness-dependent Fresnel rise scales with F90 like the rest: KHR_materials_specular weakens the whole
          // dielectric lobe, which kept grazing reflections too bright on black low-specular spheres (SpecularTest).
          let fr = (max(vec3f(1.0 - roughness), f0) - f0) * f90;
          let ks = mix(f0 + fr * pow(1.0 - nv, 5.0), lobe.irid.rgb, lobe.irid.w);
          let fssEss = ks * lut.x + lut.y * f90;
          let ems = 1.0 - (lut.x + lut.y);
          let favg = f0 + (1.0 - f0) / 21.0;
          let fmsEms = ems * fssEss * favg / (1.0 - favg * ems);
          let kd = diffuseColor * (1.0 - fssEss - fmsEms);
          var reflectionNormal = n;
          if (feature(F_ANISOTROPY) && lobe.aniso > 0.0) {
            // Bent normal of the glTF Sample Viewer (and Babylon.js): the lookup leans toward the anisotropy direction.
            let across = cross(lobe.b, v);
            let bent = cross(across, lobe.b);
            let bend = 1.0 - lobe.aniso * (1.0 - roughness);
            reflectionNormal = normalize(mix(bent, n, bend * bend * bend * bend));
          }
          let r = rotateY(reflect(-v, reflectionNormal), -g.ibl.w);
          // Mip from perceptual roughness; below the shading clamp (0.04) mirrors stay on the sharpest mip.
          let specular = textureSampleLevel(specularEnv, envSampler, r, max(roughness - 0.04, 0.0) / 0.96 * g.ibl.y).rgb;
          let irradiance = irradianceIbl(rotateY(n, -g.ibl.w));
          return (fssEss * specular + (fmsEms + kd) * irradiance) * g.ibl.x;
        }

        """;
}
