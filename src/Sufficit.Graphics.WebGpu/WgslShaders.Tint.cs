namespace Sufficit.Graphics.WebGpu;

internal static partial class WgslShaders
{
    // Transmissive shadows (C15l): transmissive casters skip the depth passes and multiply the light they let through into
    // a colour map per shadow pass (only where they lie in front of the nearest opaque caster). The executor copies the
    // maps into the shadowTint buffer: a table of FrameBuilder.TintTableWords words (shadow pass slot -> tint layer + 1,
    // 0: none; the map size in the last word), then the layers, row by row, as packed rgba8 texels.
    private static string Tint => field ??= $$"""
        const TINT_SPOT = {{FrameBuilder.TintSpotSlot}}u;
        const TINT_POINT = {{FrameBuilder.TintPointSlot}}u;
        const TINT_SIZE = {{FrameBuilder.TintSizeWord}}u;
        const TINT_HEADER = {{FrameBuilder.TintTableWords}}u;
        """ + "\n" + TintBody;

    private const string TintBody = """
        @group(0) @binding(16) var<storage, read> shadowTint: array<u32>;
        // Tint pass entry of the packet: tint draws, tint layer, opaque map (0 cascades, 1 spot, 2 point) and its layer.
        @group(2) @binding(1) var<uniform> tintPass: vec4u;

        // Light let through by the transmissive casters of shadow pass slot `slot` at uv (white without casters): four
        // bilinear taps 1.5 texels apart, which soften the layer's texel steps like the depth filter softens its edges.
        fn tintAt(slot: u32, uv: vec2f) -> vec3f {
          let entry = shadowTint[slot];
          if (entry == 0u) { return vec3f(1.0); }
          let size = shadowTint[TINT_SIZE];
          let base = TINT_HEADER + (entry - 1u) * size * size;
          let d = 0.75 / f32(size);
          return 0.25 * (tintTap(base, size, uv + vec2f(-d, -d)) + tintTap(base, size, uv + vec2f(d, -d))
            + tintTap(base, size, uv + vec2f(-d, d)) + tintTap(base, size, uv + vec2f(d, d)));
        }

        fn tintTap(base: u32, size: u32, uv: vec2f) -> vec3f {
          let p = clamp(uv, vec2f(0.0), vec2f(1.0)) * f32(size) - 0.5;
          let cell = floor(p);
          let f = p - cell;
          let last = i32(size) - 1;
          let x0 = u32(clamp(i32(cell.x), 0, last));
          let x1 = u32(clamp(i32(cell.x) + 1, 0, last));
          let y0 = u32(clamp(i32(cell.y), 0, last)) * size;
          let y1 = u32(clamp(i32(cell.y) + 1, 0, last)) * size;
          let top = mix(unpack4x8unorm(shadowTint[base + y0 + x0]).rgb, unpack4x8unorm(shadowTint[base + y0 + x1]).rgb, f.x);
          let bottom = mix(unpack4x8unorm(shadowTint[base + y1 + x0]).rgb, unpack4x8unorm(shadowTint[base + y1 + x1]).rgb, f.x);
          return mix(top, bottom, f.y);
        }

        // Coloured visibility of the cascaded light: the depth shadow times the light the transmissive casters let through,
        // cross-faded between cascades like the depth lookup.
        fn shadowTinted(world: vec3f, n: vec3f) -> vec3f {
          let lit = shadow(world, n);
          if (g.shadowParams.w < 0.5 || lit <= 0.0) { return vec3f(lit); }
          let pick = cascadePick(world);
          if (pick.x < 0.0) { return vec3f(lit); }
          let c = u32(pick.x);
          var tint = cascadeTint(c, world, n);
          if (pick.y > 0.0) {
            var next = vec3f(1.0);
            if (c + 1u < u32(g.shadowParams.y)) { next = cascadeTint(c + 1u, world, n); }
            tint = mix(tint, next, pick.y);
          }
          return lit * tint;
        }

        fn cascadeTint(c: u32, world: vec3f, n: vec3f) -> vec3f {
          let q = cascadeCoord(c, world, n);
          if (q.w < 0.5) { return vec3f(1.0); }
          return tintAt(c, q.xy);
        }

        // Coloured visibility of a point or spot light.
        fn localTinted(light: Light, world: vec3f, n: vec3f) -> vec3f {
          let lit = localShadow(light, world, n, true);
          if (lit <= 0.0) { return vec3f(0.0); }
          if (light.position.w == 1.0 && light.cone.y > 0.5) {
            let q = pointCoord(u32(light.cone.y + 0.5) - 1u, light.position.xyz, world, n);
            if (q.w >= 0.0) { return lit * tintAt(TINT_POINT + u32(q.w + 0.5), q.xy); }
          }
          if (light.position.w == 2.0 && light.cone.z > 0.5) {
            let slot = u32(light.cone.z + 0.5) - 1u;
            let q = spotCoord(slot, light, world, n);
            if (q.w >= 0.0) { return lit * tintAt(TINT_SPOT + slot, q.xy); }
          }
          return vec3f(lit);
        }

        // Visibility of directional light i (tinted: also the light filtered by transmissive casters).
        fn lightVisibility(i: u32, world: vec3f, n: vec3f, tinted: bool) -> vec3f {
          if (!feature(F_SUN_SHADOWS) || i32(i) != i32(g.params.w)) { return vec3f(1.0); }
          if (feature(F_SHADOW_TINT) && tinted) { return shadowTinted(world, n); }
          return vec3f(shadow(world, n));
        }

        fn localVisibility(light: Light, world: vec3f, n: vec3f, tinted: bool) -> vec3f {
          // Without resident local shadow maps no light has a shadow slot (and no tint layer).
          if (!feature(F_LOCAL_SHADOWS)) { return vec3f(1.0); }
          if (feature(F_SHADOW_TINT) && tinted) { return localTinted(light, world, n); }
          return vec3f(localShadow(light, world, n, true));
        }

        struct TintOut { @builtin(position) clip: vec4f, @location(0) uv: vec4f, @location(1) color: vec4f, @location(2) scale: f32 };

        @vertex fn vsShadowTint(v: VIn) -> TintOut {
          let o = instanceObject(v.instance);
          var out: TintOut;
          out.clip = shadowPass * deform(v, o)[0];
          out.uv = v.uv;
          out.color = v.color;
          out.scale = length(o.model[0].xyz);
          return out;
        }

        // Light a transmissive caster lets through, multiplied into the pass's tint layer (cleared to white). It counts
        // where the caster is in front of the nearest opaque caster (the receiver lit by the depth map is that surface).
        // A closed surface is crossed twice: each face carries the square root of the transmittance, and one interface's
        // Fresnel loss; a double-sided sheet carries both.
        @fragment fn fsShadowTint(in: TintOut) -> @location(0) vec4f {
          let baseSample = textureSample(baseTex, samp, slotUv(0u, in.uv));
          let mrSample = textureSample(mrTex, samp, slotUv(1u, in.uv));
          let transmissionSample = extSample(5u, in.uv).r;
          let thicknessSample = extSample(6u, in.uv).g;
          let specularSample = extSample(7u, in.uv).a;
          var base = m.baseColor * in.color;
          if (m.has.x > 0.5) { base = base * baseSample; }
          if (m.flags.x == 1.0 && base.a < m.flags.y) { discard; }
          var metallic = m.pbr.x;
          if (m.has.y > 0.5) { metallic = metallic * mrSample.b; }
          let transmission = clamp(m.specular.w * transmissionSample, 0.0, 1.0) * (1.0 - metallic);
          var through = base.rgb * transmission;
          let thickness = m.has2.z * thicknessSample * in.scale;
          if (m.volume.w < 1e20 && thickness > 0.0) {
            through *= pow(max(m.volume.rgb, vec3f(1e-4)), vec3f(thickness / max(m.volume.w, 1e-4)));
          }
          // A blended material's alpha still lets light through its holes.
          if (m.flags.x == 2.0) { through = mix(vec3f(1.0), through, base.a); }
          let ior = m.clearcoat.z;
          let loss = 1.0 - min(pow((ior - 1.0) / (ior + 1.0), 2.0) * m.clearcoat.w * specularSample, 1.0);
          var face = sqrt(max(through, vec3f(0.0))) * loss;
          if (m.flags.w > 0.5) { face = through * loss * loss; }
          let size = f32(shadowTint[TINT_SIZE]);
          let uv = in.clip.xy / size;
          var front = 1.0;
          if (tintPass.z == 0u) {
            front = textureSampleCompareLevel(shadowMap, shadowSampler, uv, i32(tintPass.w), in.clip.z);
          } else if (tintPass.z == 1u) {
            front = textureSampleCompareLevel(spotShadowMap, shadowSampler, uv, i32(tintPass.w), in.clip.z);
          } else {
            front = textureSampleCompareLevel(pointShadowMap, shadowSampler, uv, i32(tintPass.w), in.clip.z);
          }
          return vec4f(mix(vec3f(1.0), face, front), 1.0);
        }

        """;
}
