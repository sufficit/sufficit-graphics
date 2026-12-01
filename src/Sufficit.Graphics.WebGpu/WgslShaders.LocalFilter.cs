namespace Sufficit.Graphics.WebGpu;

internal static partial class WgslShaders
{
    /// <summary>
    /// <paramref name="taps"/> as a supported tap count: 16 (a Poisson disc, the desktop default) or 4 (a rotated grid, the
    /// mobile local-shadow profile). Values above 4 take 16.
    /// </summary>
    internal static int LocalShadowTaps(int taps) => taps is > 0 and <= 4 ? 4 : 16;

    /// <summary>The scene module with a local-shadow filter of <paramref name="taps"/> taps, in full or half precision.</summary>
    internal static string SceneWith(int taps, bool halfPrecision) => (LocalShadowTaps(taps), halfPrecision) switch
    {
        (4, false) => Scene4,
        (4, true) => SceneHalf4,
        (_, false) => Scene,
        _ => SceneHalf,
    };

    // The scene modules with the four-tap filter; only the scene module reads local shadows through a fine lookup on the
    // phone's hot path, so the other modules keep Common.
    private static string Scene4 => field ??= CommonWith(LocalFilter4) + ShaderFeatureSet.Wgsl + Vertex + Fragment + Terrain + Brdf + Extensions + Iridescence
        + Layers + Tint + DebugViews;

    private static string SceneHalf4 => field ??= "enable f16;\n" + CommonWith(LocalFilter4) + ShaderFeatureSet.Wgsl + Vertex + Fragment + Terrain + BrdfHalf
        + Extensions + Iridescence + Layers + Tint + DebugViews;

    // Desktop: 16 bilinear comparisons over a Poisson disc of LocalShadowFilterRadius texels.
    private const string LocalFilter16 = """
        // Percentage-closer filter over a 16-tap Poisson disc (each tap is a bilinear comparison); coarse lookups (fog
        // marching) take a single tap.
        fn localFilter(map: texture_depth_2d_array, uv: vec2f, layer: i32, depth: f32, texel: f32, fine: bool) -> f32 {
          if (!fine) { return textureSampleCompareLevel(map, shadowSampler, uv, layer, depth); }
          var sum = 0.0;
          for (var k = 0; k < 16; k++) {
            let tap = clamp(uv + poissonDisc[k] * (g.localShadowBias.w * texel), vec2f(0.0), vec2f(1.0));
            sum += textureSampleCompareLevel(map, shadowSampler, tap, layer, depth);
          }
          return sum / 16.0;
        }

        var<private> poissonDisc: array<vec2f, 16> = array<vec2f, 16>(
          vec2f(-0.9420, -0.3991), vec2f(0.9456, -0.7689), vec2f(-0.0942, -0.9294), vec2f(0.3450, 0.2939),
          vec2f(-0.9159, 0.4577), vec2f(-0.8154, -0.8791), vec2f(-0.3828, 0.2768), vec2f(0.9748, 0.7565),
          vec2f(0.4432, -0.9751), vec2f(0.5374, -0.4737), vec2f(-0.2650, -0.4189), vec2f(0.7920, 0.1909),
          vec2f(-0.2419, 0.9971), vec2f(-0.8141, 0.9144), vec2f(0.1998, 0.7864), vec2f(0.1438, -0.1410));
        """;

    // Mobile (C25): four bilinear comparisons on a rotated grid inside the same radius, about a 3x3-texel footprint. Each
    // tap is written out (no loop and no private array), all in f32, and nothing discards. On a Mali-G72 the 16 taps cost
    // about a third of the opaque pass of the lights demo.
    private const string LocalFilter4 = """
        // Percentage-closer filter over four taps on a rotated grid (each tap is a bilinear comparison); coarse lookups (fog
        // marching) take a single tap.
        fn localFilter(map: texture_depth_2d_array, uv: vec2f, layer: i32, depth: f32, texel: f32, fine: bool) -> f32 {
          if (!fine) { return textureSampleCompareLevel(map, shadowSampler, uv, layer, depth); }
          let r = g.localShadowBias.w * texel;
          var sum = textureSampleCompareLevel(map, shadowSampler, clamp(uv + vec2f(-0.25, -0.75) * r, vec2f(0.0), vec2f(1.0)), layer, depth);
          sum += textureSampleCompareLevel(map, shadowSampler, clamp(uv + vec2f(0.75, -0.25) * r, vec2f(0.0), vec2f(1.0)), layer, depth);
          sum += textureSampleCompareLevel(map, shadowSampler, clamp(uv + vec2f(0.25, 0.75) * r, vec2f(0.0), vec2f(1.0)), layer, depth);
          sum += textureSampleCompareLevel(map, shadowSampler, clamp(uv + vec2f(-0.75, 0.25) * r, vec2f(0.0), vec2f(1.0)), layer, depth);
          return sum * 0.25;
        }
        """;
}
