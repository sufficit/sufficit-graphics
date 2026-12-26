namespace Sufficit.Graphics.WebGpu;

internal static partial class WgslShaders
{
    private const string CubeFace = """
        struct EnvParams { face: f32, roughness: f32, sourceSize: f32, samples: f32 };
        @group(0) @binding(0) var<uniform> env: EnvParams;
        struct FaceOut { @builtin(position) pos: vec4f, @location(0) uv: vec2f };
        @vertex fn vs(@builtin(vertex_index) i: u32) -> FaceOut {
          let p = array(vec2f(-1.0, -1.0), vec2f(3.0, -1.0), vec2f(-1.0, 3.0));
          var o: FaceOut;
          o.pos = vec4f(p[i], 0.0, 1.0);
          o.uv = vec2f(p[i].x, -p[i].y); // texel space: u right, v down, in [-1, 1]
          return o;
        }
        // WebGPU cube face order +X, -X, +Y, -Y, +Z, -Z.
        fn faceDirection(face: i32, uv: vec2f) -> vec3f {
          switch face {
            case 0: { return normalize(vec3f(1.0, -uv.y, -uv.x)); }
            case 1: { return normalize(vec3f(-1.0, -uv.y, uv.x)); }
            case 2: { return normalize(vec3f(uv.x, 1.0, uv.y)); }
            case 3: { return normalize(vec3f(uv.x, -1.0, -uv.y)); }
            case 4: { return normalize(vec3f(uv.x, -uv.y, 1.0)); }
            default: { return normalize(vec3f(-uv.x, -uv.y, -1.0)); }
          }
        }
        const PI = 3.14159265;
        """;

    /// <summary>Projects the equirectangular environment onto one cube face.</summary>
    internal const string Equirect = CubeFace + """
        @group(0) @binding(1) var source: texture_2d<f32>;
        @group(0) @binding(2) var samp: sampler;
        @fragment fn fs(in: FaceOut) -> @location(0) vec4f {
          let d = faceDirection(i32(env.face), in.uv);
          let uv = vec2f(atan2(d.z, d.x) / (2.0 * PI) + 0.5, acos(clamp(d.y, -1.0, 1.0)) / PI);
          return vec4f(textureSampleLevel(source, samp, uv, 0.0).rgb, 1.0);
        }
        """;

    /// <summary>GGX prefilter of one face and mip, with filtered importance sampling from the mipmapped base cube.</summary>
    internal const string Prefilter = CubeFace + """
        @group(0) @binding(1) var source: texture_cube<f32>;
        @group(0) @binding(2) var samp: sampler;
        fn hammersley(i: u32, n: u32) -> vec2f {
          var b = i;
          b = (b << 16u) | (b >> 16u);
          b = ((b & 0x55555555u) << 1u) | ((b & 0xAAAAAAAAu) >> 1u);
          b = ((b & 0x33333333u) << 2u) | ((b & 0xCCCCCCCCu) >> 2u);
          b = ((b & 0x0F0F0F0Fu) << 4u) | ((b & 0xF0F0F0F0u) >> 4u);
          b = ((b & 0x00FF00FFu) << 8u) | ((b & 0xFF00FF00u) >> 8u);
          return vec2f(f32(i) / f32(n), f32(b) * 2.3283064365386963e-10);
        }
        @fragment fn fs(in: FaceOut) -> @location(0) vec4f {
          let n = faceDirection(i32(env.face), in.uv);
          if (env.roughness < 0.001) { return vec4f(textureSampleLevel(source, samp, n, 0.0).rgb, 1.0); }
          let up = select(vec3f(0.0, 0.0, 1.0), vec3f(1.0, 0.0, 0.0), abs(n.z) > 0.999);
          let tx = normalize(cross(up, n));
          let ty = cross(n, tx);
          let a = env.roughness * env.roughness;
          // Rough mips have few texels but wide lobes: with the base count, filtered importance sampling reads 2x2 mips of
          // the source and smears bright areas across the lobe (a 45-degree cap at roughness 1 came out 16% dim). Scale
          // the count with roughness^4 (64x at roughness 1); the extra work stays below the sharp mips' cost.
          let count = u32(env.samples * max(1.0, 64.0 * env.roughness * env.roughness * env.roughness * env.roughness));
          let texelSolidAngle = 4.0 * PI / (6.0 * env.sourceSize * env.sourceSize);
          var sum = vec3f(0.0);
          var weight = 0.0;
          for (var i = 0u; i < count; i++) {
            let xi = hammersley(i, count);
            let phi = 2.0 * PI * xi.x;
            let cosTheta = sqrt((1.0 - xi.y) / (1.0 + (a * a - 1.0) * xi.y));
            let sinTheta = sqrt(1.0 - cosTheta * cosTheta);
            let h = tx * (sinTheta * cos(phi)) + ty * (sinTheta * sin(phi)) + n * cosTheta;
            let l = normalize(2.0 * dot(n, h) * h - n);
            let nl = dot(n, l);
            if (nl > 0.0) {
              // Karis: N = V = R; pdf of l is D(h) / 4.
              let d = a * a / (PI * pow(cosTheta * cosTheta * (a * a - 1.0) + 1.0, 2.0));
              let sampleSolidAngle = 1.0 / (f32(count) * d / 4.0 + 1e-4);
              let lod = max(0.5 * log2(sampleSolidAngle / texelSolidAngle) + 1.0, 0.0);
              sum += textureSampleLevel(source, samp, l, lod).rgb * nl;
              weight += nl;
            }
          }
          return vec4f(sum / max(weight, 1e-4), 1.0);
        }
        """;

    /// <summary>
    /// Output pass: volumetric in-scattering (fog, light cones, halos), the ambient occlusion of the occlusion pass
    /// (upsampled when it ran at a reduced resolution), exposure, tone mapping and the exact sRGB transfer function from
    /// the HDR target.
    /// </summary>
    internal static string Output(bool multisampled, int fogSteps = 32) => Common + (multisampled
        ? "@group(1) @binding(1) var sceneDepth: texture_depth_multisampled_2d;\n"
        : "@group(1) @binding(1) var sceneDepth: texture_depth_2d;\n") + Volumetrics.Replace("$FOG_STEPS$",
            ValidateFogSteps(fogSteps).ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal) + DepthWorld + OcclusionUpsample + FogReduced
        // No newline in the placeholder: a Windows checkout gives raw strings CRLF line endings, and "$FRAGMENTS$\n" never
        // matched there, leaving a "$" in the WGSL ("invalid character found" on every Windows CI run of 4f2341b).
        + OutputBody.Replace("$FRAGMENTS$", OutputFragments, StringComparison.Ordinal);

    // Two entry points from one body (C# writes it twice rather than calling a WGSL function: a Mali-G72 ran the shared
    // function about 0.7 ms slower at full resolution). fsOutput reads one texel per pixel at the canvas resolution;
    // fsOutputScaled (dynamic resolution) samples the smaller scene bilinearly and reads depth, occlusion and bloom at the
    // matching position of the render targets.
    private static string OutputFragments => field ??=
        OutputFragment.Replace("$NAME$", "fsOutput", StringComparison.Ordinal).Replace("$IN$", "OutVOut", StringComparison.Ordinal)
            .Replace("$TEXEL$", "textureLoad(hdr, vec2i(in.pos.xy), 0)", StringComparison.Ordinal).Replace("$POS$.x", "in.pos.x", StringComparison.Ordinal)
            .Replace("$POS$.y", "in.pos.y", StringComparison.Ordinal).Replace("$POS$", "in.pos.xy", StringComparison.Ordinal) + "\n"
        + OutputFragment.Replace("$NAME$", "fsOutputScaled", StringComparison.Ordinal).Replace("$IN$", "OutScaledVOut", StringComparison.Ordinal)
            .Replace("$TEXEL$", "textureSampleLevel(hdr, envSampler, in.uv, 0.0)", StringComparison.Ordinal)
            .Replace("$POS$", "scaledPos", StringComparison.Ordinal)
            .Replace("let texel = textureSampleLevel(hdr, envSampler, in.uv, 0.0);", "let texel = textureSampleLevel(hdr, envSampler, in.uv, 0.0);\n  let scaledPos = in.uv * vec2f(textureDimensions(hdr));", StringComparison.Ordinal) + "\n";

    private const string OutputBody = """
        @group(1) @binding(0) var hdr: texture_2d<f32>;
        @group(1) @binding(2) var bloomTexture: texture_2d<f32>;

        fn bloomAt(pos: vec2f) -> vec3f {
          if (g.bloom.x <= 0.0) { return vec3f(0.0); }
          let uv = pos / vec2f(textureDimensions(hdr));
          return textureSampleLevel(bloomTexture, envSampler, uv, 0.0).rgb * g.bloom.x;
        }
        // Parts the frame does not reach (PassGraph.SkipFog, SkipFogMarch, SkipSky): the compiler removes their code.
        // Bit 8 adds the sharpening instead (PassGraph.AddSharpen), bit 16 the depth of field (PassGraph.AddDepthOfField).
        override outputSkips: u32 = 0u;
        // What a neighbour adds to the sharpening; the background (no coverage) counts as the pixel itself: no halo there.
        fn sharpenTap(pos: vec2f, size: vec2f, own: vec3f) -> vec3f {
          let tap = textureSampleLevel(hdr, envSampler, pos / size, 0.0);
          return select(own, tap.rgb, tap.a >= 0.999);
        }
        // Blur radius of the depth of field at a pixel, in pixels of the scene target.
        fn focusBlur(pixel: vec2i, size: vec2f) -> f32 {
          let p = clamp(pixel, vec2i(0), vec2i(size) - 1);
          let depth = max(viewDepth(p, size, textureLoad(sceneDepth, p, 0)), 1e-3);
          return min(abs(1.0 - g.fogParams.w / depth), 1.0) * g.debug.w * 0.015 * size.y;
        }
        struct OutVOut { @builtin(position) pos: vec4f };
        @vertex fn vsOutput(@builtin(vertex_index) i: u32) -> OutVOut {
          let p = array(vec2f(-1.0, -1.0), vec2f(3.0, -1.0), vec2f(-1.0, 3.0));
          return OutVOut(vec4f(p[i], 0.0, 1.0));
        }
        // Dynamic resolution: uv is the canvas position in [0, 1] (top left origin). A separate vertex stage keeps the
        // varying out of the full-resolution path.
        struct OutScaledVOut { @builtin(position) pos: vec4f, @location(0) uv: vec2f };
        @vertex fn vsOutputScaled(@builtin(vertex_index) i: u32) -> OutScaledVOut {
          let p = array(vec2f(-1.0, -1.0), vec2f(3.0, -1.0), vec2f(-1.0, 3.0));
          return OutScaledVOut(vec4f(p[i], 0.0, 1.0), vec2f(p[i].x * 0.5 + 0.5, 0.5 - p[i].y * 0.5));
        }
        fn neutral(c: vec3f) -> vec3f {
          let start = 0.8 - 0.04;
          let x = min(c.r, min(c.g, c.b));
          let offset = select(0.04, x - 6.25 * x * x, x < 0.08);
          var color = c - offset;
          let peak = max(color.r, max(color.g, color.b));
          if (peak < start) { return color; }
          let d = 1.0 - start;
          let newPeak = 1.0 - d * d / (peak + d - start);
          color = color * (newPeak / peak);
          let g2 = 1.0 - 1.0 / (0.15 * (peak - newPeak) + 1.0);
          return mix(color, vec3f(newPeak), g2);
        }
        fn aces(c: vec3f) -> vec3f {
          // Stephen Hill's fit of the ACES RRT+ODT.
          let i = mat3x3f(0.59719, 0.07600, 0.02840, 0.35458, 0.90834, 0.13383, 0.04823, 0.01566, 0.83777);
          let o = mat3x3f(1.60475, -0.10208, -0.00327, -0.53108, 1.10813, -0.07276, -0.07367, -0.00605, 1.07602);
          let v = i * c;
          let a = v * (v + 0.0245786) - 0.000090537;
          let b = v * (0.983729 * v + 0.4329510) + 0.238081;
          return o * (a / b);
        }
        fn agx(c: vec3f) -> vec3f {
          // AgX base (Troy Sobotka) with the polynomial fit used by three.js and Filament.
          let inset = mat3x3f(0.856627153315983, 0.137318972929847, 0.11189821299995, 0.0951212405381588, 0.761241990602591, 0.0767994186031903, 0.0482516061458583, 0.101439036467562, 0.811302368396859);
          let outset = mat3x3f(1.1271005818144368, -0.1413297634984383, -0.14132976349843826, -0.11060664309660323, 1.157823702216272, -0.11060664309660294, -0.016493938717834573, -0.016493938717834257, 1.2519364065950405);
          var v = inset * max(c, vec3f(1e-10));
          v = clamp((log2(v) + 12.47393) / 16.5, vec3f(0.0), vec3f(1.0));
          let x2 = v * v; let x4 = x2 * x2;
          v = 15.5 * x4 * x2 - 40.14 * x4 * v + 31.96 * x4 - 6.868 * x2 * v + 0.4298 * x2 + 0.1191 * v - 0.00232;
          v = outset * v;
          return pow(max(v, vec3f(0.0)), vec3f(2.2)); // back to linear for the sRGB encode below
        }
        // Procedural sky (SkyState.Write): the sun disc with limb darkening, the moon as a sphere lit from the sun's
        // direction (so its phase follows the sun) and opaque to the stars behind it, and stars fixed to the celestial
        // sphere, which turns about the pole by the sidereal angle. pixel: the angle between neighbouring pixels.
        fn celestial(dir: vec3f, pixel: f32) -> vec3f {
          var c = vec3f(0.0);
          let toSun = dot(dir, g.sky[0].xyz);
          if (toSun > g.sky[0].w) {
            let mu = sqrt(1.0 - clamp((1.0 - toSun) / (1.0 - g.sky[0].w), 0.0, 1.0));
            c += g.sky[1].rgb * (1.0 - 0.6 * (1.0 - mu)) / 0.8;
          }
          let toMoon = dot(dir, g.sky[2].xyz);
          if (toMoon > g.sky[2].w) {
            let offset = (dir - g.sky[2].xyz * toMoon) / sqrt(max(1.0 - g.sky[2].w * g.sky[2].w, 1e-12));
            let normal = offset - g.sky[2].xyz * sqrt(max(1.0 - dot(offset, offset), 0.0));
            return c + g.sky[3].rgb * (max(dot(normal, g.sky[0].xyz), 0.0) + 0.015);
          }
          if (g.sky[4].x > 0.0 && dir.y > -0.05) { c += stars(dir, pixel) * (g.sky[4].x * smoothstep(-0.05, 0.25, dir.y)); }
          return c;
        }
        fn starHash(cell: vec3f) -> vec4f {
          var q = vec3u(vec3i(cell) + vec3i(4096));
          q = q * 1664525u + vec3u(1013904223u);
          q.x += q.y * q.z; q.y += q.z * q.x; q.z += q.x * q.y;
          q = q ^ (q >> vec3u(16u));
          q.x += q.y * q.z; q.y += q.z * q.x; q.z += q.x * q.y;
          return vec4f(vec3f(q), f32(q.x ^ q.z)) * (1.0 / 4294967296.0);
        }
        fn stars(dir: vec3f, pixel: f32) -> vec3f {
          // Into the frame of the celestial sphere: turn back by the sidereal angle about the pole (Rodrigues).
          let k = g.sky[5].xyz;
          let ca = cos(g.sky[5].w); let sa = -sin(g.sky[5].w);
          let d = dir * ca + cross(k, dir) * sa + k * (dot(k, dir) * (1.0 - ca));
          let cell = floor(d * 96.0);
          let h = starHash(cell);
          // About one cell in 25 holds a star, kept a quarter of a cell from the edges so one cell covers its footprint.
          if (h.w > 0.04) { return vec3f(0.0); }
          let star = normalize(cell + 0.25 + 0.5 * h.xyz);
          let angle2 = max(2.0 * (1.0 - dot(d, star)), 0.0);
          let size = max(pixel, 1e-5) * 0.7;
          let brightness = 0.15 + 4.0 * pow(h.w * 25.0, 6.0);
          let tint = mix(vec3f(1.0, 0.82, 0.66), vec3f(0.74, 0.84, 1.0), h.z);
          return tint * (brightness * exp(-angle2 / (size * size)));
        }
        fn srgb(c: vec3f) -> vec3f {
          return select(1.055 * pow(c, vec3f(1.0 / 2.4)) - 0.055, c * 12.92, c <= vec3f(0.0031308));
        }
        $FRAGMENTS$
        fn display(linear: vec3f) -> vec3f {
          var c = max(linear * g.params.x, vec3f(0.0));
          let mode = i32(g.skyColor.w);
          if (mode == 1) { c = neutral(c); } else if (mode == 2) { c = agx(c); } else if (mode >= 3) { c = aces(c); }
          if (mode == 4) {
            // Render Fidelity harness: pow(clip(c, 0, 0.9999), 1 / 2.2), then truncation to 8 bits (half a step down,
            // since the 8-bit target rounds).
            return max(pow(clamp(c, vec3f(0.0), vec3f(0.9999)), vec3f(1.0 / 2.2)) - 0.5 / 255.0, vec3f(0.0));
          }
          return srgb(clamp(c, vec3f(0.0), vec3f(1.0)));
        }
        """;

    private const string OutputFragment = """
        @fragment fn $NAME$(in: $IN$) -> @location(0) vec4f {
          let texel = $TEXEL$;
          var background = g.clear.rgb;
          // DebugView.Overdraw: red counts the surfaces shaded at the pixel (additive pipelines); one is dark blue, eight red.
          if (g.debug.y > 1.5) {
            if (texel.a <= 0.0) { return vec4f(background, 1.0); }
            let t = clamp((texel.r - 1.0) / 7.0, 0.0, 1.0);
            return vec4f(clamp(vec3f(1.5 - abs(4.0 * t - 3.0), 1.5 - abs(4.0 * t - 2.0), 1.5 - abs(4.0 * t - 1.0)), vec3f(0.0), vec3f(1.0)) * 0.85 + 0.1, 1.0);
          }
          // Debug views that show values (SceneLighting.DebugView): the scene target as it is, over the background colour.
          if (g.debug.y > 0.5) {
            let value = select(texel.rgb, texel.rgb / max(texel.a, 1e-4), texel.a < 0.999 && texel.a > 0.0);
            return vec4f(mix(background, clamp(value, vec3f(0.0), vec3f(1.0)), clamp(texel.a, 0.0, 1.0)), 1.0);
          }
          if ((outputSkips & 4u) == 0u && g.clear.w > 0.5 && g.ibl.z > 0.5) {
            // Skybox: environment radiance along the view ray, tone mapped like the scene.
            let size = vec2f(textureDimensions(hdr));
            let ndc = vec2f($POS$.x / size.x * 2.0 - 1.0, 1.0 - $POS$.y / size.y * 2.0);
            // Reverse-Z: depth 0 is the far plane.
            let far = g.inverseViewProj * vec4f(ndc, 0.0, 1.0);
            let dir = normalize(far.xyz / far.w - g.cameraPos.xyz);
            let c = cos(-g.ibl.w); let s = sin(-g.ibl.w);
            let r = vec3f(c * dir.x + s * dir.z, dir.y, -s * dir.x + c * dir.z);
            var sky = textureSampleLevel(specularEnv, envSampler, r, 0.0).rgb * g.ibl.x;
            // Procedural sky (C27): sharp sun and moon discs and stars over the map generated from it. The angle to the
            // next pixel sizes the stars.
            if (g.sky[1].w > 0.5) {
              let side = g.inverseViewProj * vec4f(ndc.x + 2.0 / size.x, ndc.y, 0.0, 1.0);
              sky += celestial(dir, distance(normalize(side.xyz / side.w - g.cameraPos.xyz), dir));
            }
            background = display(sky);
          }
          // Fog and light shafts: march the view ray to the scene (or 150 m for the sky).
          var scene = select(texel.rgb, texel.rgb / max(texel.a, 1e-4), texel.a < 0.999 && texel.a > 0.0);
          if ((outputSkips & 8u) != 0u && texel.a >= 0.999) {
            let size = vec2f(textureDimensions(hdr));
            let left = sharpenTap($POS$ - vec2f(1.0, 0.0), size, scene); let right = sharpenTap($POS$ + vec2f(1.0, 0.0), size, scene);
            let up = sharpenTap($POS$ - vec2f(0.0, 1.0), size, scene); let down = sharpenTap($POS$ + vec2f(0.0, 1.0), size, scene);
            // The limits keep an HDR highlight from ringing black or glowing around itself.
            let low = min(scene, min(min(left, right), min(up, down))) * 0.5;
            let high = max(scene, max(max(left, right), max(up, down))) * 1.5;
            scene = clamp(scene + (4.0 * scene - left - right - up - down) * (0.25 * g.debug.z), low, high);
          }
          if ((outputSkips & 16u) != 0u && texel.a >= 0.999) {
            let size = vec2f(textureDimensions(hdr));
            let radius = focusBlur(vec2i($POS$), size);
            if (radius > 0.25) {
              // Golden-angle disc. A tap counts only as far as its own blur reaches, so a subject in focus does not smear
              // over the blurred ground behind it; the sky (no coverage) is left out.
              var sum = scene; var total = 1.0;
              for (var i = 0u; i < 16u; i++) {
                let reach = sqrt((f32(i) + 0.5) / 16.0) * radius;
                let angle = f32(i) * 2.39996323;
                let at = $POS$ + reach * vec2f(cos(angle), sin(angle));
                let tap = textureSampleLevel(hdr, envSampler, at / size, 0.0);
                let weight = select(0.0, clamp(focusBlur(vec2i(floor(at)), size) - reach + 1.0, 0.0, 1.0), tap.a >= 0.999);
                sum += tap.rgb * weight; total += weight;
              }
              scene = mix(scene, sum / total, smoothstep(0.25, 1.25, radius));
            }
          }
          if (texel.a > 0.0) { scene *= occlusionAt(vec2i($POS$), vec2f(textureDimensions(hdr))); }
          if ((outputSkips & 1u) == 0u && g.fog.w > 0.0) {
            let pixel = vec2i($POS$);
            let z = textureLoad(sceneDepth, pixel, 0);
            let size = vec2f(textureDimensions(hdr));
            let ndc = vec4f($POS$.x / size.x * 2.0 - 1.0, 1.0 - $POS$.y / size.y * 2.0, z, 1.0);
            let p = g.inverseViewProj * ndc;
            var rayEnd = p.xyz / p.w;
            let dir = normalize(rayEnd - g.cameraPos.xyz);
            if (z <= 0.0 || texel.a <= 0.0) { rayEnd = g.cameraPos.xyz + dir * 150.0; }
            var fogged: vec4f;
            if ((outputSkips & 2u) != 0u || g.fogParams.z > 1.5) { fogged = fogAt(clamp(pixel, vec2i(0), vec2i(size) - 1), size); }
            else { fogged = volumetrics(g.cameraPos.xyz, rayEnd, $POS$); }
            if (texel.a <= 0.0) {
              // Sky: fog over the (already display-encoded) background colour, approximated in linear light.
              let sky = pow(background, vec3f(2.2)) * fogged.a + fogged.rgb;
              return vec4f(display(sky + bloomAt($POS$)), 1.0);
            }
            scene = scene * fogged.a + fogged.rgb;
          }
          if (texel.a <= 0.0) {
            // Keep the background colour exact unless a glow spills over it.
            let glow = bloomAt($POS$);
            // Add only the glow's own contribution in display space, so the untouched background stays exact.
            let linear = pow(background, vec3f(2.2));
            return vec4f(background + max(display(linear + glow) - display(linear), vec3f(0.0)), 1.0);
          }
          scene += bloomAt($POS$);
          // Over the background the colour is premultiplied by coverage (glass, rain): undo it before tone mapping.
          let shaded = display(scene);
          // Partially covered background pixels (blended edges) mix with the background.
          return vec4f(mix(background, shaded, clamp(texel.a, 0.0, 1.0)), 1.0);
        }
        """;
}
