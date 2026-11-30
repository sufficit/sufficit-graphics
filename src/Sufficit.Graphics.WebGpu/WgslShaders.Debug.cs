namespace Sufficit.Graphics.WebGpu;

internal static partial class WgslShaders
{
    // SceneLighting.DebugView in the scene shader: g.debug.x is the view (the DebugView value). Channel and geometry views
    // return before lighting; the output pass copies them as they are (g.debug.y 1) or, for the overdraw count, maps them to
    // a heat ramp (g.debug.y 2). The branch is on a uniform, so it keeps
    // derivatives valid and costs nothing when the view is None.
    private const string DebugViews = """
        fn debugSrgb(c: vec3f) -> vec3f {
          let x = clamp(c, vec3f(0.0), vec3f(1.0));
          return select(1.055 * pow(x, vec3f(1.0 / 2.4)) - 0.055, x * 12.92, x <= vec3f(0.0031308));
        }

        // Dark blue through cyan, green and yellow to red over t in [0, 1].
        fn debugHeat(t: f32) -> vec3f {
          let x = clamp(t, 0.0, 1.0);
          return clamp(vec3f(1.5 - abs(4.0 * x - 3.0), 1.5 - abs(4.0 * x - 2.0), 1.5 - abs(4.0 * x - 1.0)), vec3f(0.0), vec3f(1.0)) * 0.85 + 0.1;
        }

        // Cascade of the point (blended over the transition band), darkened by its shadow.
        fn debugCascades(world: vec3f, n: vec3f) -> vec3f {
          if (g.shadowParams.w < 0.5) { return vec3f(0.35); }
          let pick = cascadePick(world);
          if (pick.x < 0.0) { return vec3f(0.5); }
          let tints = array(vec3f(0.9, 0.2, 0.2), vec3f(0.2, 0.8, 0.25), vec3f(0.25, 0.4, 0.95), vec3f(0.95, 0.85, 0.2));
          let c = u32(pick.x);
          let tint = mix(tints[min(c, 3u)], tints[min(c + 1u, 3u)], pick.y);
          return tint * (0.35 + 0.65 * shadow(world, n));
        }

        // Local lights listed for the point's cluster (16 or more is red).
        fn debugClusters(world: vec3f) -> vec3f {
          if (u32(g.clusterParams.w) == 0u) { return vec3f(0.3); }
          return debugHeat(f32(localRange(world).y) / 16.0);
        }

        // Triangle edges (about 1.5 pixels, from the barycentric corner) over grey faces shaded by their facing.
        fn debugWire(bary: vec3f, width: vec3f, n: vec3f, world: vec3f) -> vec3f {
          let d = bary / max(width, vec3f(1e-6));
          let edge = 1.0 - smoothstep(0.5, 1.5, min(d.x, min(d.y, d.z)));
          let facing = abs(dot(n, normalize(g.cameraPos.xyz - world)));
          return mix(vec3f(0.12 + 0.3 * facing), vec3f(1.0, 0.75, 0.2), edge);
        }

        fn debugChannel(view: u32, base: vec4f, metallic: f32, roughness: f32, occlusion: f32, emissive: vec3f, shading: vec3f, geometric: vec3f,
            tbn: mat3x3f, uv: vec4f, world: vec3f) -> vec3f {
          switch (view) {
            case 1u: { return debugSrgb(base.rgb); }
            case 2u: { return vec3f(base.a); }
            case 3u: { return vec3f(metallic); }
            case 4u: { return vec3f(roughness); }
            case 5u: { return vec3f(occlusion); }
            case 6u: { return debugSrgb(emissive); }
            case 7u: { return shading * 0.5 + 0.5; }
            case 8u: { return geometric * 0.5 + 0.5; }
            case 9u: { return normalize(tbn[0]) * 0.5 + 0.5; }
            case 10u: { return normalize(tbn[1]) * 0.5 + 0.5; }
            case 11u: { return vec3f(fract(uv.xy), 0.0); }
            case 12u: { return vec3f(fract(uv.zw), 0.0); }
            case 15u: { return debugCascades(world, geometric); }
            case 16u: { return debugClusters(world); }
            default: { return vec3f(1.0, 0.0, 1.0); }
          }
        }
        """;
}
