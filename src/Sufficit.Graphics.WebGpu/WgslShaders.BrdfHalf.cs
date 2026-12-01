namespace Sufficit.Graphics.WebGpu;

internal static partial class WgslShaders
{
    /// <summary>
    /// Scene shader with the colour terms of the BRDF and of image-based lighting in half precision (WGSL <c>f16</c>), for
    /// devices with <c>shader-f16</c> when C# decides so (<see cref="RenderQuality.HalfPrecision"/>). Directions, the GGX
    /// distribution and visibility (whose peak exceeds the f16 range on smooth surfaces), positions, depth, shadow lookups
    /// and radiance stay in f32; only Fresnel, diffuse and the split-sum colour terms (values in [0, 1]) use f16.
    /// </summary>
    internal static string SceneHalf => field ??= "enable f16;\n" + Common + ShaderFeatureSet.Wgsl + Vertex + Fragment + Terrain + BrdfHalf + Extensions + Iridescence
        + Layers + Tint + DebugViews;

    // Brdf with the colour terms in f16 (same signatures, so the rest of the scene shader is shared).
    private const string BrdfHalf = """
        // irid: thin-film Fresnel (rgb) and its weight; t and b: anisotropy direction and bitangent; aniso: strength.
        struct Lobe { irid: vec4f, t: vec3f, aniso: f32, b: vec3f };

        fn pow5h(x: f16) -> f16 { let x2 = x * x; return x2 * x2 * x; }

        fn brdf(n: vec3f, v: vec3f, l: vec3f, diffuseColor: vec3f, f0: vec3f, f90: f32, roughness: f32, lobe: Lobe) -> vec3f {
          let h = normalize(l + v);
          let nl = max(dot(n, l), 0.0);
          let nv = max(abs(dot(n, v)), 1e-4);
          let nh = max(dot(n, h), 0.0);
          let vh = max(dot(v, h), 0.0);
          let a = roughness * roughness;
          let f0h = vec3<f16>(f0);
          let f = mix(f0h + (vec3<f16>(f16(f90)) - f0h) * pow5h(1.0h - f16(vh)), vec3<f16>(lobe.irid.rgb), f16(lobe.irid.w));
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
          let diffuse = (vec3<f16>(1.0h) - f) * vec3<f16>(diffuseColor) * f16(1.0 / PI);
          // The specular peak can exceed the f16 range: it multiplies the colour in f32.
          return vec3f(diffuse) * nl + vec3f(f) * (specular * nl);
        }

        // Split-sum IBL with multiple-scattering compensation (Fdez-Agüera 2019), colour terms in f16.
        fn ambientIbl(n: vec3f, v: vec3f, diffuseColor: vec3f, f0: vec3f, f90: f32, roughness: f32, lobe: Lobe) -> vec3f {
          let nv = clamp(dot(n, v), 1e-4, 1.0);
          let lut = vec2<f16>(textureSampleLevel(brdfLut, envSampler, vec2f(nv, roughness), 0.0).rg);
          let f0h = vec3<f16>(f0);
          let f90h = f16(f90);
          let fr = (max(vec3<f16>(1.0h - f16(roughness)), f0h) - f0h) * f90h;
          let ks = mix(f0h + fr * pow5h(1.0h - f16(nv)), vec3<f16>(lobe.irid.rgb), f16(lobe.irid.w));
          let fssEss = ks * lut.x + lut.y * f90h;
          let ems = 1.0h - (lut.x + lut.y);
          let favg = f0h + (vec3<f16>(1.0h) - f0h) / 21.0h;
          let fmsEms = ems * fssEss * favg / (vec3<f16>(1.0h) - favg * ems);
          let kd = vec3<f16>(diffuseColor) * (vec3<f16>(1.0h) - fssEss - fmsEms);
          var reflectionNormal = n;
          if (feature(F_ANISOTROPY) && lobe.aniso > 0.0) {
            let across = cross(lobe.b, v);
            let bent = cross(across, lobe.b);
            let bend = 1.0 - lobe.aniso * (1.0 - roughness);
            reflectionNormal = normalize(mix(bent, n, bend * bend * bend * bend));
          }
          let r = rotateY(reflect(-v, reflectionNormal), -g.ibl.w);
          let specular = textureSampleLevel(specularEnv, envSampler, r, max(roughness - 0.04, 0.0) / 0.96 * g.ibl.y).rgb;
          let irradiance = irradianceIbl(rotateY(n, -g.ibl.w));
          // Radiance stays in f32 (HDR environments exceed the f16 range).
          return (vec3f(fssEss) * specular + vec3f(fmsEms + kd) * irradiance) * g.ibl.x;
        }

        """;
}
