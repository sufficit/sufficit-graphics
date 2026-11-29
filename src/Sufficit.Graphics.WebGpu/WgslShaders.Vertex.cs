namespace Sufficit.Graphics.WebGpu;

internal static partial class WgslShaders
{
    private const string Vertex = """
        struct VOut {
          @builtin(position) clip: vec4f, @location(0) world: vec3f, @location(1) normal: vec3f,
          @location(2) uv: vec2f, @location(3) color: vec4f, @location(4) scale: f32,
        };

        @vertex fn vs(v: VIn) -> VOut {
          let o = objects[instances[v.instance]];
          let d = deform(v, o);
          var out: VOut;
          out.clip = g.viewProj * d[0];
          out.world = d[0].xyz;
          out.normal = (o.normal * vec4f(d[1].xyz, 0.0)).xyz;
          out.uv = v.uv;
          out.color = v.color;
          out.scale = length(o.model[0].xyz); // volume thickness is given in mesh units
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
