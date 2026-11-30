namespace Sufficit.Graphics.WebGpu;

internal static partial class WgslShaders
{
    /// <summary>
    /// Ambient occlusion pass (module <c>occlusion</c>): screen-space occlusion from the depth buffer only, into an
    /// <c>rg16float</c> target at the resolution divisor <c>g.ao.z</c> (1 or 2): red is the occlusion factor, green the
    /// view depth of the surface, which the output pass uses to upsample without bleeding across edges.
    /// Position and normal are reconstructed from neighbouring depth texels, then <c>g.ao.w</c> hemisphere samples (a
    /// golden-angle spiral rotated per pixel) test whether the scene in front hides them.
    /// </summary>
    internal static string OcclusionPass(bool multisampled) => Common + (multisampled
        ? "@group(1) @binding(0) var sceneDepth: texture_depth_multisampled_2d;\n"
        : "@group(1) @binding(0) var sceneDepth: texture_depth_2d;\n") + DepthWorld + OcclusionBody;

    // World position of a depth texel (xyz) and its depth (w); reverse-Z, so the cleared depth (sky) is 0. viewDepth is the
    // distance along the view axis at a pixel, from the last row of the inverse matrix only (four products instead of a
    // matrix and a divide): both passes compare surfaces with it.
    private const string DepthWorld = """
        fn worldAt(pixel: vec2i, size: vec2f) -> vec4f {
          let p = clamp(pixel, vec2i(0), vec2i(size) - 1);
          let z = textureLoad(sceneDepth, p, 0);
          let ndc = vec4f((f32(p.x) + 0.5) / size.x * 2.0 - 1.0, 1.0 - (f32(p.y) + 0.5) / size.y * 2.0, z, 1.0);
          let w = g.inverseViewProj * ndc;
          return vec4f(w.xyz / w.w, z);
        }

        fn viewDepth(pixel: vec2i, size: vec2f, z: f32) -> f32 {
          let m = g.inverseViewProj;
          let x = (f32(pixel.x) + 0.5) / size.x * 2.0 - 1.0;
          let y = 1.0 - (f32(pixel.y) + 0.5) / size.y * 2.0;
          return abs(1.0 / (m[0].w * x + m[1].w * y + m[2].w * z + m[3].w));
        }

        """;

    private const string OcclusionBody = """
        // View depth written for the sky (no surface): the largest half float, so no surface pixel takes its occlusion.
        const SKY_DEPTH = 65504.0;

        struct OcclusionOut { @builtin(position) pos: vec4f };
        @vertex fn vsOcclusion(@builtin(vertex_index) i: u32) -> OcclusionOut {
          let p = array(vec2f(-1.0, -1.0), vec2f(3.0, -1.0), vec2f(-1.0, 3.0));
          return OcclusionOut(vec4f(p[i], 0.0, 1.0));
        }

        @fragment fn fsOcclusion(in: OcclusionOut) -> @location(0) vec4f {
          let size = vec2f(textureDimensions(sceneDepth));
          // A reduced target reads the top-left depth texel of its block (the output pass upsamples from those positions).
          let pixel = min(vec2i(in.pos.xy) * max(i32(g.ao.z), 1), vec2i(size) - 1);
          let center = worldAt(pixel, size);
          if (center.w <= 0.0) { return vec4f(1.0, SKY_DEPTH, 0.0, 0.0); }
          return vec4f(ambientOcclusion(pixel, size, center), viewDepth(pixel, size, center.w), 0.0, 0.0);
        }

        fn ambientOcclusion(pixel: vec2i, size: vec2f, center: vec4f) -> f32 {
          // Per axis, take the neighbour on the same surface (smaller depth step) so silhouettes do not bend the normal.
          let right = worldAt(pixel + vec2i(1, 0), size).xyz - center.xyz;
          let left = center.xyz - worldAt(pixel - vec2i(1, 0), size).xyz;
          let down = worldAt(pixel + vec2i(0, 1), size).xyz - center.xyz;
          let up = center.xyz - worldAt(pixel - vec2i(0, 1), size).xyz;
          let dx = select(left, right, dot(right, right) < dot(left, left));
          let dy = select(up, down, dot(down, down) < dot(up, up));
          var n = normalize(cross(dx, dy));
          if (dot(n, g.cameraPos.xyz - center.xyz) < 0.0) { n = -n; }
          let angle = fract(52.9829189 * fract(dot(vec2f(pixel), vec2f(0.06711056, 0.00583715)))) * 6.2831853;
          let helper = select(vec3f(0.0, 1.0, 0.0), vec3f(1.0, 0.0, 0.0), abs(n.y) > 0.99);
          let t0 = normalize(cross(n, helper));
          let b0 = cross(n, t0);
          let t = t0 * cos(angle) + b0 * sin(angle);
          let b = cross(n, t);
          let radius = g.ao.y;
          let count = max(i32(g.ao.w), 1);
          let total = f32(count);
          var occlusion = 0.0;
          for (var i = 0; i < count; i++) {
            let fi = f32(i);
            let phi = fi * 2.3999632;                    // golden-angle spiral
            let r = sqrt((fi + 0.5) / total);
            let height = sqrt(max(1.0 - r * r, 0.0));
            let scale = mix(0.15, 1.0, (fi / total) * (fi / total));
            let s = center.xyz + (t * (r * cos(phi)) + b * (r * sin(phi)) + n * height) * radius * scale;
            let clip = g.viewProj * vec4f(s, 1.0);
            let uv = vec2f(clip.x / clip.w * 0.5 + 0.5, 0.5 - clip.y / clip.w * 0.5);
            if (any(uv < vec2f(0.0)) || any(uv > vec2f(1.0))) { continue; }
            let scene = worldAt(vec2i(uv * size), size);
            let toSample = distance(g.cameraPos.xyz, s);
            let toScene = distance(g.cameraPos.xyz, scene.xyz);
            if (toScene < toSample - 0.03 * radius) {
              occlusion += smoothstep(0.0, 1.0, radius / max(distance(center.xyz, scene.xyz), 1e-3));
            }
          }
          return clamp(1.0 - occlusion / total * g.ao.x, 0.0, 1.0);
        }
        """;

    // Output pass side: the occlusion of a full-resolution pixel. At full resolution a load; below it, the four nearest
    // occlusion texels weighted bilinearly. Where their view depths differ by more than 5% (an edge in the footprint),
    // the weights also follow how close each texel's depth is to this pixel's (a relative difference of 2.5% halves a
    // weight), so dark contact shadows do not leak onto the surfaces in front of them; only those pixels read the depth
    // buffer (on a Mali-G72 that halved the cost of the upsampling).
    private const string OcclusionUpsample = """
        @group(1) @binding(3) var occlusionTexture: texture_2d<f32>;

        fn occlusionAt(pixel: vec2i, size: vec2f) -> f32 {
          if (g.ao.w <= 0.0) { return 1.0; }
          let scale = max(i32(g.ao.z), 1);
          if (scale == 1) { return textureLoad(occlusionTexture, pixel, 0).r; }
          let last = vec2i(textureDimensions(occlusionTexture)) - 1;
          let f = vec2f(pixel) / f32(scale);
          let base = vec2i(floor(f));
          let t = f - floor(f);
          let s0 = textureLoad(occlusionTexture, clamp(base, vec2i(0), last), 0);
          let s1 = textureLoad(occlusionTexture, clamp(base + vec2i(1, 0), vec2i(0), last), 0);
          let s2 = textureLoad(occlusionTexture, clamp(base + vec2i(0, 1), vec2i(0), last), 0);
          let s3 = textureLoad(occlusionTexture, clamp(base + vec2i(1, 1), vec2i(0), last), 0);
          var w = vec4f((1.0 - t.x) * (1.0 - t.y), t.x * (1.0 - t.y), (1.0 - t.x) * t.y, t.x * t.y);
          let depths = vec4f(s0.g, s1.g, s2.g, s3.g);
          let near = min(min(depths.x, depths.y), min(depths.z, depths.w));
          let far = max(max(depths.x, depths.y), max(depths.z, depths.w));
          if (far - near > 0.05 * near) {
            let d = viewDepth(pixel, size, textureLoad(sceneDepth, pixel, 0));
            let r = abs(depths - d) / (0.025 * max(d, 1e-3));
            w = (w + 1e-3) / (1.0 + r * r);
          }
          return dot(vec4f(s0.r, s1.r, s2.r, s3.r), w) / dot(w, vec4f(1.0));
        }

        """;
}
