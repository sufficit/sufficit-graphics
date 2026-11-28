namespace Sufficit.Graphics.WebGpu;

/// <summary>WGSL sources owned by C#. The JavaScript layer compiles them as received.</summary>
internal static partial class WgslShaders
{
    /// <summary>Scene shader: glTF metallic-roughness PBR, punctual lights, shadows, GPU skinning and morph targets.</summary>
    internal const string Scene = Common + Vertex + Fragment;

    private const string Common = """
        struct Light { position: vec4f, direction: vec4f, color: vec4f, cone: vec4f };
        struct Globals {
          viewProj: mat4x4f,
          cameraPos: vec4f,
          skyColor: vec4f,     // hemispheric upper colour * intensity; w tone mapping (0 none, 1 Khronos PBR Neutral)
          groundColor: vec4f,  // hemispheric lower colour * intensity
          params: vec4f,       // x exposure, y 1/gamma, z light count, w shadow light index
          shadowViewProj: mat4x4f,
          shadowParams: vec4f, // x depth bias, y normal bias (world), z texel size, w enabled
          lights: array<Light, 8>,
          clear: vec4f,        // display-space background colour
          ibl: vec4f,          // x intensity, y specular mip count - 1, z enabled, w rotation around +Y
          sh: array<vec4f, 9>, // diffuse irradiance / π (SH9)
          inverseViewProj: mat4x4f,
        };
        struct Object { model: mat4x4f, normal: mat4x4f, info: vec4u, info2: vec4u };
        struct Material {
          baseColor: vec4f, emissive: vec4f, pbr: vec4f, flags: vec4f,
          uv0: vec4f, uv1: vec4f, has: vec4f, has2: vec4f,
        };

        @group(0) @binding(0) var<uniform> g: Globals;
        @group(0) @binding(1) var<storage, read> objects: array<Object>;
        @group(0) @binding(2) var<storage, read> joints: array<mat4x4f>;
        @group(0) @binding(3) var<storage, read> deltas: array<vec4f>;
        @group(0) @binding(4) var<storage, read> weights: array<f32>;
        @group(0) @binding(5) var shadowMap: texture_depth_2d;
        @group(0) @binding(6) var shadowSampler: sampler_comparison;
        @group(0) @binding(7) var specularEnv: texture_cube<f32>;
        @group(0) @binding(8) var envSampler: sampler;
        @group(0) @binding(9) var brdfLut: texture_2d<f32>;

        struct VIn {
          @location(0) position: vec3f, @location(1) normal: vec3f, @location(2) uv: vec2f,
          @location(3) color: vec4f, @location(4) joints: vec4f, @location(5) weights: vec4f,
          @builtin(instance_index) instance: u32, @builtin(vertex_index) vertex: u32,
        };

        // Morph targets, then skinning, then the model matrix (glTF order).
        fn deform(v: VIn, o: Object) -> array<vec4f, 2> {
          var pos = vec4f(v.position, 1.0);
          var nrm = vec4f(v.normal, 0.0);
          let count = o.info2.x;
          for (var t = 0u; t < o.info.w; t++) {
            let w = weights[o.info2.y + t];
            let base = o.info.z + t * 2u * count;
            pos = pos + vec4f(deltas[base + v.vertex].xyz * w, 0.0);
            nrm = nrm + vec4f(deltas[base + count + v.vertex].xyz * w, 0.0);
          }
          if (o.info.y == 1u) {
            let j = vec4u(v.joints) + vec4u(o.info.x);
            let skin = joints[j.x] * v.weights.x + joints[j.y] * v.weights.y + joints[j.z] * v.weights.z + joints[j.w] * v.weights.w;
            pos = skin * pos;
            nrm = skin * nrm;
          }
          return array<vec4f, 2>(o.model * pos, nrm);
        }

        @vertex fn vsShadow(v: VIn) -> @builtin(position) vec4f {
          return g.shadowViewProj * deform(v, objects[v.instance])[0];
        }

        """;
}
