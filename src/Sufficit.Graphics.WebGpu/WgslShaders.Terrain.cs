namespace Sufficit.Graphics.WebGpu;

internal static partial class WgslShaders
{
    // Layered terrain (C30, TerrainLayers): blends up to four tiling layers by the splat weights. The texels come from the
    // slots the fragment shader samples anyway (MaterialBlock.TerrainSlot), so the terrain path adds arithmetic, not
    // samples, and without height blending it skips the layers that weigh nothing at a pixel; behind F_TERRAIN, a pipeline of an ordinary material compiles none of it. TerrainQuality (C31) removes the
    // normal maps (F_TERRAIN_NORMALS) and the height blend (F_TERRAIN_HEIGHT) from the terrain pipelines.
    private const string Terrain = """
        // Terrain words (MaterialBlock.WriteTerrain): [0] count, height-blend depth, splat, mask of layers with a base colour
        // map (bits 0 to 3) and of detail layers (bits 4 to 7), which multiply the blend; per layer i: [1 + 2i] colour and roughness, [2 + 2i] metallic, normal scale (0: no map), height scale, offset.
        struct TerrainSurface { albedo: vec3f, normal: vec3f, roughness: f32, metallic: f32 };

        // Written out for the four layers, without a private array or a loop: Mali GPUs size registers for such code badly (C25).
        fn terrainAlbedo(texel: vec4f, bit: u32) -> vec4f { return select(vec4f(1.0), texel, (u32(m.terrain[0].w) & bit) != 0u); }

        // Base colour of a layer, read only where the layer has weight. The branch varies per pixel, so the derivatives that
        // choose the mip level are taken before it.
        fn terrainTexel(map: texture_2d<f32>, uv: vec2f, weight: f32) -> vec4f {
          let dx = dpdx(uv);
          let dy = dpdy(uv);
          var texel = vec4f(1.0);
          if (weight > 0.0) { texel = textureSampleGrad(map, samp, uv, dx, dy); }
          return texel;
        }

        fn terrainBlend(t0: vec4f, t1: vec4f, t2: vec4f, t3: vec4f, n0: vec4f, n1: vec4f, n2: vec4f, n3: vec4f, splat: vec4f) -> TerrainSurface {
          let count = m.terrain[0].x;
          let present = vec4f(1.0, select(0.0, 1.0, count > 1.5), select(0.0, 1.0, count > 2.5), select(0.0, 1.0, count > 3.5));
          var w = select(vec4f(1.0, 0.0, 0.0, 0.0), splat, m.terrain[0].z > 0.5) * present;
          let a0 = terrainAlbedo(t0, 1u);
          let a1 = terrainAlbedo(t1, 2u);
          let a2 = terrainAlbedo(t2, 4u);
          let a3 = terrainAlbedo(t3, 8u);
          let bits = u32(m.terrain[0].w);
          let covers = select(vec4f(1.0), vec4f(0.0), (vec4u(bits) & vec4u(16u, 32u, 64u, 128u)) != vec4u(0u));
          let strength = w * (vec4f(1.0) - covers);
          w = w * covers;
          // Height blend: within `depth` of the highest weighted height the layers mix, below it they vanish.
          let depth = m.terrain[0].y;
          if (feature(F_TERRAIN_HEIGHT) && depth > 0.0) {
            let h = vec4f(a0.a, a1.a, a2.a, a3.a) * vec4f(m.terrain[2].z, m.terrain[4].z, m.terrain[6].z, m.terrain[8].z)
              + vec4f(m.terrain[2].w, m.terrain[4].w, m.terrain[6].w, m.terrain[8].w);
            let hw = (h + w) * covers;
            let top = max(max(hw.x, hw.y), max(hw.z, hw.w)) - depth;
            w = max(hw - vec4f(top), vec4f(0.0)) * step(vec4f(1e-4), w);
          }
          w = w / max(w.x + w.y + w.z + w.w, 1e-4);
          var s: TerrainSurface;
          s.albedo = a0.rgb * m.terrain[1].rgb * w.x + a1.rgb * m.terrain[3].rgb * w.y + a2.rgb * m.terrain[5].rgb * w.z
            + a3.rgb * m.terrain[7].rgb * w.w;
          s.albedo = s.albedo * mix(vec3f(1.0), a0.rgb * m.terrain[1].rgb, strength.x) * mix(vec3f(1.0), a1.rgb * m.terrain[3].rgb, strength.y)
            * mix(vec3f(1.0), a2.rgb * m.terrain[5].rgb, strength.z) * mix(vec3f(1.0), a3.rgb * m.terrain[7].rgb, strength.w);
          s.normal = vec3f(0.0, 0.0, 1.0);
          var rough = vec4f(m.terrain[1].w, m.terrain[3].w, m.terrain[5].w, m.terrain[7].w);
          if (feature(F_TERRAIN_NORMALS)) {
            // Tangent-space normals: the weighted tilts of the layers with a map (normal scale 0 without one), then z.
            let scales = vec4f(m.terrain[2].y, m.terrain[4].y, m.terrain[6].y, m.terrain[8].y);
            let tw = scales * w;
            let tilt = (n0.xy * 2.0 - 1.0) * tw.x + (n1.xy * 2.0 - 1.0) * tw.y + (n2.xy * 2.0 - 1.0) * tw.z + (n3.xy * 2.0 - 1.0) * tw.w;
            s.normal = normalize(vec3f(tilt, sqrt(max(1.0 - dot(tilt, tilt), 0.0))));
            // A normal map's alpha (1 when it has none) scales the layer's roughness.
            rough = rough * select(vec4f(1.0), vec4f(n0.a, n1.a, n2.a, n3.a), scales != vec4f(0.0));
          }
          s.roughness = dot(rough, w);
          s.metallic = dot(vec4f(m.terrain[2].x, m.terrain[4].x, m.terrain[6].x, m.terrain[8].x), w);
          return s;
        }

        """;
}
