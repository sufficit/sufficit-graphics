namespace Sufficit.Graphics.WebGpu;

internal static partial class WgslShaders
{
    /// <summary>
    /// Bloom chain: a 4-tap downsample with a soft threshold and Karis averaging on the first step (no fireflies), then a
    /// 9-tap tent upsample added onto each larger mip. Parameters come from the globals (intensity, threshold, knee).
    /// </summary>
    internal static string Bloom => field ??= Common + """
        struct BloomParams { texel: vec2f, first: f32, unused: f32 };
        @group(1) @binding(0) var bloomSource: texture_2d<f32>;
        @group(1) @binding(1) var bloomSampler: sampler;
        @group(1) @binding(2) var<uniform> bloomParams: BloomParams;
        struct BloomOut { @builtin(position) pos: vec4f, @location(0) uv: vec2f };

        @vertex fn vsBloom(@builtin(vertex_index) i: u32) -> BloomOut {
          let p = array(vec2f(-1.0, -1.0), vec2f(3.0, -1.0), vec2f(-1.0, 3.0));
          var o: BloomOut;
          o.pos = vec4f(p[i], 0.0, 1.0);
          o.uv = vec2f(p[i].x * 0.5 + 0.5, 0.5 - p[i].y * 0.5);
          return o;
        }

        fn luminance(c: vec3f) -> f32 { return dot(c, vec3f(0.2126, 0.7152, 0.0722)); }

        // Soft knee around the threshold, applied to the brightest parts only.
        fn bright(c: vec3f) -> vec3f {
          let threshold = g.bloom.y;
          let knee = max(threshold * g.bloom.z, 1e-4);
          let l = luminance(c);
          let soft = clamp(l - threshold + knee, 0.0, 2.0 * knee);
          let weight = max(soft * soft / (4.0 * knee), l - threshold) / max(l, 1e-4);
          return c * max(weight, 0.0);
        }

        @fragment fn fsBloomDown(in: BloomOut) -> @location(0) vec4f {
          let t = bloomParams.texel;
          let a = textureSampleLevel(bloomSource, bloomSampler, in.uv + vec2f(-t.x, -t.y), 0.0).rgb;
          let b = textureSampleLevel(bloomSource, bloomSampler, in.uv + vec2f(t.x, -t.y), 0.0).rgb;
          let c = textureSampleLevel(bloomSource, bloomSampler, in.uv + vec2f(-t.x, t.y), 0.0).rgb;
          let d = textureSampleLevel(bloomSource, bloomSampler, in.uv + vec2f(t.x, t.y), 0.0).rgb;
          if (bloomParams.first > 0.5) {
            // Karis average: weight each tap by 1 / (1 + luma) so single hot pixels cannot flicker.
            let wa = 1.0 / (1.0 + luminance(a)); let wb = 1.0 / (1.0 + luminance(b));
            let wc = 1.0 / (1.0 + luminance(c)); let wd = 1.0 / (1.0 + luminance(d));
            let average = (bright(a) * wa + bright(b) * wb + bright(c) * wc + bright(d) * wd) / (wa + wb + wc + wd);
            return vec4f(average, 1.0);
          }
          return vec4f((a + b + c + d) * 0.25, 1.0);
        }

        @fragment fn fsBloomUp(in: BloomOut) -> @location(0) vec4f {
          let t = bloomParams.texel;
          var sum = textureSampleLevel(bloomSource, bloomSampler, in.uv, 0.0).rgb * 4.0;
          sum += (textureSampleLevel(bloomSource, bloomSampler, in.uv + vec2f(t.x, 0.0), 0.0).rgb
            + textureSampleLevel(bloomSource, bloomSampler, in.uv - vec2f(t.x, 0.0), 0.0).rgb
            + textureSampleLevel(bloomSource, bloomSampler, in.uv + vec2f(0.0, t.y), 0.0).rgb
            + textureSampleLevel(bloomSource, bloomSampler, in.uv - vec2f(0.0, t.y), 0.0).rgb) * 2.0;
          sum += textureSampleLevel(bloomSource, bloomSampler, in.uv + t, 0.0).rgb
            + textureSampleLevel(bloomSource, bloomSampler, in.uv - t, 0.0).rgb
            + textureSampleLevel(bloomSource, bloomSampler, in.uv + vec2f(t.x, -t.y), 0.0).rgb
            + textureSampleLevel(bloomSource, bloomSampler, in.uv + vec2f(-t.x, t.y), 0.0).rgb;
          // Scatter: how much each smaller (wider) mip adds to the next larger one.
          return vec4f(sum / 16.0 * g.bloom.w, 1.0);
        }
        """;
}
