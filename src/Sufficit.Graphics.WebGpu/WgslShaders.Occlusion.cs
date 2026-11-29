namespace Sufficit.Graphics.WebGpu;

internal static partial class WgslShaders
{
    // Screen-space ambient occlusion from the depth buffer only: position and normal are reconstructed from neighbouring
    // pixels, then 12 hemisphere samples (rotated per pixel) test whether the scene in front hides them.
    private const string Occlusion = """
        fn worldAt(pixel: vec2i, size: vec2f) -> vec4f {
          let p = clamp(pixel, vec2i(0), vec2i(size) - 1);
          let z = textureLoad(sceneDepth, p, 0);
          let ndc = vec4f((f32(p.x) + 0.5) / size.x * 2.0 - 1.0, 1.0 - (f32(p.y) + 0.5) / size.y * 2.0, z, 1.0);
          let w = g.inverseViewProj * ndc;
          return vec4f(w.xyz / w.w, z);
        }

        fn ambientOcclusion(pixel: vec2i, size: vec2f) -> f32 {
          if (g.ao.x <= 0.0) { return 1.0; }
          let center = worldAt(pixel, size);
          if (center.w <= 0.0) { return 1.0; } // reverse-Z: cleared depth (sky) is 0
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
          var occlusion = 0.0;
          for (var i = 0; i < 12; i++) {
            let fi = f32(i);
            let phi = fi * 2.3999632;                    // golden-angle spiral
            let r = sqrt((fi + 0.5) / 12.0);
            let height = sqrt(max(1.0 - r * r, 0.0));
            let scale = mix(0.15, 1.0, (fi / 12.0) * (fi / 12.0));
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
          return clamp(1.0 - occlusion / 12.0 * g.ao.x, 0.0, 1.0);
        }

        """;
}
