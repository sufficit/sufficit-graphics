namespace Sufficit.Graphics.WebGpu;

internal static partial class WgslShaders
{
    private const string Vertex = CulledVertex + """
        struct VOut {
          @builtin(position) clip: vec4f, @location(0) world: vec3f, @location(1) normal: vec3f,
          @location(2) uv: vec4f, @location(3) color: vec4f, @location(4) scale: f32,
          @location(5) tangent: vec4f, // world tangent and bitangent sign (w 0: no TANGENT attribute)
          // Barycentric corner: meaningful for DebugView.Wireframe, whose meshes give every corner its own vertex.
          @location(6) bary: vec3f,
        };

        @vertex fn vs(v: VIn) -> VOut {
          let o = instanceObject(v.instance);
          let d = deform(v, o);
          var out: VOut;
          out.clip = g.viewProj * d[0];
          out.world = d[0].xyz;
          out.normal = (o.normal * vec4f(d[1].xyz, 0.0)).xyz;
          out.uv = v.uv;
          out.color = v.color;
          out.scale = length(o.model[0].xyz); // volume thickness is given in mesh units
          // A mirroring model matrix flips the handedness of cross(normal, tangent): keep the bitangent pointing along +V.
          let mirror = sign(dot(cross(o.model[0].xyz, o.model[1].xyz), o.model[2].xyz));
          out.tangent = vec4f((o.model * vec4f(d[2].xyz, 0.0)).xyz, v.tangent.w * mirror);
          let corner = v.vertex % 3u;
          out.bary = vec3f(f32(corner == 0u), f32(corner == 1u), f32(corner == 2u));
          return out;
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
