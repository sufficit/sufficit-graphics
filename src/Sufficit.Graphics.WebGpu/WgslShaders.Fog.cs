namespace Sufficit.Graphics.WebGpu;

internal static partial class WgslShaders
{
    internal static int ValidateFogScale(int scale) => scale is 1 or 2 ? scale
        : throw new ArgumentOutOfRangeException(nameof(scale), scale, "The fog resolution divisor must be 1 or 2.");

    // Reduced-resolution fog, in the output module. fsFog integrates the ray of the top-left pixel of each block into an
    // rgba16float target (in-scattering, transmittance); fogAt rebuilds a full-resolution pixel from the four nearest
    // samples, weighted bilinearly and, across a depth edge, by how close each sample's view depth is to the pixel's.
    private const string FogReduced = """
        @group(1) @binding(4) var fogTexture: texture_2d<f32>;

        @fragment fn fsFog(in: OutVOut) -> @location(0) vec4f {
          let size = vec2f(textureDimensions(sceneDepth));
          let pixel = min(vec2i(in.pos.xy) * max(i32(g.fogParams.z), 1), vec2i(size) - 1);
          let pos = vec2f(pixel) + 0.5;
          let z = textureLoad(sceneDepth, pixel, 0);
          let p = g.inverseViewProj * vec4f(pos.x / size.x * 2.0 - 1.0, 1.0 - pos.y / size.y * 2.0, z, 1.0);
          var rayEnd = p.xyz / p.w;
          if (z <= 0.0) { rayEnd = g.cameraPos.xyz + normalize(rayEnd - g.cameraPos.xyz) * 150.0; }
          return volumetrics(g.cameraPos.xyz, rayEnd, pos);
        }

        // View depth, with the sky (cleared depth) far behind every surface.
        fn fogDepth(pixel: vec2i, size: vec2f) -> f32 {
          let z = textureLoad(sceneDepth, pixel, 0);
          if (z <= 0.0) { return 65504.0; }
          return viewDepth(pixel, size, z);
        }

        fn fogAt(pixel: vec2i, size: vec2f) -> vec4f {
          let scale = i32(g.fogParams.z);
          let last = vec2i(textureDimensions(fogTexture)) - 1;
          let edge = vec2i(size) - 1;
          let f = vec2f(pixel) / f32(scale);
          let c0 = clamp(vec2i(floor(f)), vec2i(0), last);
          let c1 = min(c0 + 1, last);
          let t = f - floor(f);
          var w = vec4f((1.0 - t.x) * (1.0 - t.y), t.x * (1.0 - t.y), (1.0 - t.x) * t.y, t.x * t.y);
          let depths = vec4f(fogDepth(min(c0 * scale, edge), size), fogDepth(min(vec2i(c1.x, c0.y) * scale, edge), size),
            fogDepth(min(vec2i(c0.x, c1.y) * scale, edge), size), fogDepth(min(c1 * scale, edge), size));
          let near = min(min(depths.x, depths.y), min(depths.z, depths.w));
          let far = max(max(depths.x, depths.y), max(depths.z, depths.w));
          if (far - near > 0.05 * near) {
            let d = fogDepth(pixel, size);
            let r = abs(depths - d) / (0.025 * max(d, 1e-3));
            w = (w + 1e-3) / (1.0 + r * r);
          }
          let sum = textureLoad(fogTexture, c0, 0) * w.x + textureLoad(fogTexture, vec2i(c1.x, c0.y), 0) * w.y
            + textureLoad(fogTexture, vec2i(c0.x, c1.y), 0) * w.z + textureLoad(fogTexture, c1, 0) * w.w;
          return sum / dot(w, vec4f(1.0));
        }

        """;
}
