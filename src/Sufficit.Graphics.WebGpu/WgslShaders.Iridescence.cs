namespace Sufficit.Graphics.WebGpu;

internal static partial class WgslShaders
{
    // KHR_materials_iridescence: Airy summation of a thin film over the base (Belcour and Barla 2017), as in the glTF
    // Sample Viewer. The spectral sensitivity is evaluated in XYZ and converted to linear Rec. 709.
    private const string Iridescence = """
        fn iorToFresnel0(transmittedIor: vec3f, incidentIor: f32) -> vec3f {
          let r = (transmittedIor - vec3f(incidentIor)) / (transmittedIor + vec3f(incidentIor));
          return r * r;
        }

        fn schlick1(f0: f32, cosine: f32) -> f32 { return f0 + (1.0 - f0) * pow(1.0 - cosine, 5.0); }

        fn filmSensitivity(opd: f32, shift: vec3f) -> vec3f {
          let phase = 2.0 * PI * opd * 1.0e-9;
          let amplitude = vec3f(5.4856e-13, 4.4201e-13, 5.2481e-13);
          let center = vec3f(1.6810e+06, 1.7953e+06, 2.2084e+06);
          let spread = vec3f(4.3278e+09, 9.3046e+09, 6.6121e+09);
          var xyz = amplitude * sqrt(2.0 * PI * spread) * cos(center * phase + shift) * exp(-phase * phase * spread);
          xyz.x += 9.7470e-14 * sqrt(2.0 * PI * 4.5282e+09) * cos(2.2399e+06 * phase + shift.x) * exp(-4.5282e+09 * phase * phase);
          xyz /= 1.0685e-7;
          let toRec709 = mat3x3f(3.2404542, -0.9692660, 0.0556434, -1.5371385, 1.8760108, -0.2040259, -0.4985314, 0.0415560, 1.0572252);
          return toRec709 * xyz;
        }

        // Fresnel of a film of index filmIor and the given thickness (nm) over a base of reflectance baseF0.
        fn iridescence(outsideIor: f32, filmIor: f32, cosTheta1: f32, thickness: f32, baseF0: vec3f) -> vec3f {
          // A vanishing film reduces to the base: blend its index toward the outside medium.
          let eta2 = mix(outsideIor, filmIor, smoothstep(0.0, 0.03, thickness));
          let sinTheta2Sq = pow(outsideIor / eta2, 2.0) * (1.0 - cosTheta1 * cosTheta1);
          let cosTheta2Sq = 1.0 - sinTheta2Sq;
          if (cosTheta2Sq < 0.0) { return vec3f(1.0); } // total internal reflection
          let cosTheta2 = sqrt(cosTheta2Sq);
          let r0 = pow((eta2 - outsideIor) / (eta2 + outsideIor), 2.0);
          let r12 = schlick1(r0, cosTheta1);
          let t121 = 1.0 - r12;
          let phi12 = select(0.0, PI, eta2 < outsideIor);
          let phi21 = PI - phi12;
          let baseSqrt = sqrt(clamp(baseF0, vec3f(0.0), vec3f(0.9999)));
          let baseIor = (1.0 + baseSqrt) / (1.0 - baseSqrt);
          let r1 = iorToFresnel0(baseIor, eta2);
          let r23 = r1 + (1.0 - r1) * pow(1.0 - cosTheta2, 5.0);
          let phi23 = select(vec3f(0.0), vec3f(PI), baseIor < vec3f(eta2));
          let opd = 2.0 * eta2 * thickness * cosTheta2;
          let phi = vec3f(phi21) + phi23;
          let r123 = clamp(r12 * r23, vec3f(1e-5), vec3f(0.9999));
          let root = sqrt(r123);
          let rs = t121 * t121 * r23 / (vec3f(1.0) - r123);
          var intensity = r12 + rs;
          var cm = rs - t121;
          for (var order = 1; order <= 2; order++) {
            cm *= root;
            intensity += cm * 2.0 * filmSensitivity(f32(order) * opd, f32(order) * phi);
          }
          return max(intensity, vec3f(0.0));
        }

        """;
}
