namespace Sufficit.Graphics.WebGpu;

/// <summary>WGSL sources owned by C#. The JavaScript layer compiles them as received.</summary>
internal static class WgslShaders
{
    /// <summary>Scene shader: glTF metallic-roughness PBR with GPU skinning.</summary>
    internal const string Scene = """
        struct Globals {
          viewProj: mat4x4f,
          cameraPos: vec4f,
          sunDir: vec4f,      // xyz: direction the light travels
          sunColor: vec4f,    // rgb * intensity
          skyColor: vec4f,    // hemispheric upper colour * intensity
          groundColor: vec4f, // hemispheric lower colour * intensity
          params: vec4f,      // x: exposure, y: 1/gamma
        };
        struct Object { model: mat4x4f, normal: mat4x4f, info: vec4u };
        struct Material {
          baseColor: vec4f, emissive: vec4f, pbr: vec4f, flags: vec4f,
          uv0: vec4f, uv1: vec4f, has: vec4f, has2: vec4f,
        };

        @group(0) @binding(0) var<uniform> g: Globals;
        @group(0) @binding(1) var<storage, read> objects: array<Object>;
        @group(0) @binding(2) var<storage, read> joints: array<mat4x4f>;
        @group(1) @binding(0) var<uniform> m: Material;
        @group(1) @binding(1) var samp: sampler;
        @group(1) @binding(2) var baseTex: texture_2d<f32>;
        @group(1) @binding(3) var mrTex: texture_2d<f32>;
        @group(1) @binding(4) var normalTex: texture_2d<f32>;
        @group(1) @binding(5) var occTex: texture_2d<f32>;
        @group(1) @binding(6) var emisTex: texture_2d<f32>;

        struct VIn {
          @location(0) position: vec3f, @location(1) normal: vec3f, @location(2) uv: vec2f,
          @location(3) color: vec4f, @location(4) joints: vec4f, @location(5) weights: vec4f,
          @builtin(instance_index) instance: u32,
        };
        struct VOut {
          @builtin(position) clip: vec4f, @location(0) world: vec3f, @location(1) normal: vec3f,
          @location(2) uv: vec2f, @location(3) color: vec4f,
        };

        @vertex fn vs(v: VIn) -> VOut {
          let o = objects[v.instance];
          var pos = vec4f(v.position, 1.0);
          var nrm = vec4f(v.normal, 0.0);
          if (o.info.y == 1u) {
            let j = vec4u(v.joints) + vec4u(o.info.x);
            let skin = joints[j.x] * v.weights.x + joints[j.y] * v.weights.y + joints[j.z] * v.weights.z + joints[j.w] * v.weights.w;
            pos = skin * pos;
            nrm = skin * nrm;
          }
          let world = o.model * pos;
          var out: VOut;
          out.clip = g.viewProj * world;
          out.world = world.xyz;
          out.normal = (o.normal * vec4f(nrm.xyz, 0.0)).xyz;
          out.uv = v.uv;
          out.color = v.color;
          return out;
        }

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

          var base = m.baseColor * in.color;
          if (m.has.x > 0.5) { base = base * baseSample; }
          if (m.flags.x == 1.0 && base.a < m.flags.y) { discard; }
          if (m.flags.x == 0.0) { base.a = 1.0; }
          if (m.has.z > 0.5) { n = mapped; }

          var metallic = m.pbr.x;
          var roughness = m.pbr.y;
          if (m.has.y > 0.5) { roughness = roughness * mrSample.g; metallic = metallic * mrSample.b; }
          roughness = clamp(roughness, 0.04, 1.0);
          var emissive = m.emissive.rgb;
          if (m.has2.x > 0.5) { emissive = emissive * emSample; }

          var color: vec3f;
          if (m.flags.z > 0.5) {
            color = base.rgb;
          } else {
            let v = normalize(g.cameraPos.xyz - in.world);
            let l = normalize(-g.sunDir.xyz);
            let h = normalize(l + v);
            let nl = max(dot(n, l), 0.0);
            let nv = max(abs(dot(n, v)), 1e-4);
            let nh = max(dot(n, h), 0.0);
            let vh = max(dot(v, h), 0.0);
            let a = roughness * roughness;
            let a2 = a * a;
            let f0 = mix(vec3f(0.04), base.rgb, metallic);
            let f = f0 + (1.0 - f0) * pow(1.0 - vh, 5.0);
            let d = a2 / (PI * pow(nh * nh * (a2 - 1.0) + 1.0, 2.0));
            let vis = 0.5 / max(nl * sqrt(nv * nv * (1.0 - a2) + a2) + nv * sqrt(nl * nl * (1.0 - a2) + a2), 1e-5);
            let diffuse = (1.0 - f) * (1.0 - metallic) * base.rgb / PI;
            // Babylon-compatible units: light intensity is radiance (no π factor on punctual lights).
            let direct = (diffuse + f * d * vis) * nl * g.sunColor.rgb;
            let hemi = mix(g.groundColor.rgb, g.skyColor.rgb, n.y * 0.5 + 0.5);
            var ambient = hemi * base.rgb * (1.0 - metallic);
            if (m.has.w > 0.5) { ambient = ambient * mix(1.0, occSample, m.pbr.w); }
            color = direct + ambient;
          }
          color = color + emissive;
          let mapped_ = pow(max(color * g.params.x, vec3f(0.0)), vec3f(g.params.y));
          return vec4f(mapped_, base.a);
        }
        """;

    /// <summary>Full-screen blit used to build mip levels.</summary>
    internal const string Mipmap = """
        @group(0) @binding(0) var src: texture_2d<f32>;
        @group(0) @binding(1) var samp: sampler;
        struct VOut { @builtin(position) pos: vec4f, @location(0) uv: vec2f };
        @vertex fn vs(@builtin(vertex_index) i: u32) -> VOut {
          let p = array(vec2f(-1.0, -1.0), vec2f(3.0, -1.0), vec2f(-1.0, 3.0));
          var o: VOut;
          o.pos = vec4f(p[i], 0.0, 1.0);
          o.uv = vec2f(p[i].x * 0.5 + 0.5, 0.5 - p[i].y * 0.5);
          return o;
        }
        @fragment fn fs(in: VOut) -> @location(0) vec4f { return textureSample(src, samp, in.uv); }
        """;
}
