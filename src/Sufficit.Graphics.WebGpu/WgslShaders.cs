namespace Sufficit.Graphics.WebGpu;

/// <summary>WGSL sources owned by C#. The JavaScript layer compiles them as received.</summary>
internal static partial class WgslShaders
{
    /// <summary>Scene shader: glTF metallic-roughness PBR, punctual lights, shadows, GPU skinning and morph targets.</summary>
    internal static string Scene => field ??= Common + ShaderFeatureSet.Wgsl + Vertex + Fragment + Terrain + Brdf + Extensions + Iridescence + Layers + Tint + DebugViews;

    private static string Common => field ??= CommonWith(LocalFilter16);

    // Common with the given local-shadow filter (C25: 16 taps on the desktop, 4 in the mobile profile). The globals struct is
    // generated from GlobalsLayout, the single definition shared with the frame builder.
    private static string CommonWith(string filter) => """
        // cone: x outer cosine, y point-shadow slot + 1, z spot-shadow slot + 1, w spot-shadow texel width per metre
        struct Light { position: vec4f, direction: vec4f, color: vec4f, cone: vec4f };
        """ + "\n" + GlobalsLayout.Wgsl + """
        struct Object { model: mat4x4f, normal: mat4x4f, info: vec4u, info2: vec4u, wind: vec4f }; // info2.z: press response (f32 bits), info2.w: ground cover range and depth (2 x f16); wind: bend, base y, reference height, flutter
        // One texture slot: KHR_texture_transform rows (u.xyz, v.xyz), UV set in u.w, texture unit (core: bound) in v.w.
        struct TexSlot { u: vec4f, v: vec4f };
        struct Material {
          baseColor: vec4f, emissive: vec4f, pbr: vec4f, flags: vec4f,
          misc: vec4f,         // x clear coat normal scale, y dispersion
          anisotropy: vec4f,   // strength, cos and sin of the rotation
          has: vec4f, has2: vec4f, // has2: emissive map, porosity, thickness
          clearcoat: vec4f,    // factor, roughness, ior, specular factor
          specular: vec4f,     // specular colour, transmission
          sheen: vec4f,        // colour, roughness
          volume: vec4f,       // attenuation colour, attenuation distance (>= 1e30 means none)
          iridescence: vec4f,  // factor, film ior, thickness minimum and maximum (nm)
          diffuseTransmission: vec4f, // colour, factor (KHR_materials_diffuse_transmission)
          spare4: vec4f, spare5: vec4f,
          // base colour, metallic-roughness, normal, occlusion, emissive; transmission, thickness, specular, specular
          // colour, clear coat, clear coat roughness, clear coat normal, sheen colour, sheen roughness, iridescence,
          // iridescence thickness, anisotropy, glossiness (specular-glossiness materials), diffuse transmission, diffuse
          // transmission colour
          slots: array<TexSlot, 20>,
          terrain: array<vec4f, 9>, // layered terrain (C30, MaterialBlock.WriteTerrain); zero for other materials
        };

        @group(0) @binding(0) var<uniform> g: Globals;
        @group(0) @binding(1) var<storage, read> objects: array<Object>;
        @group(0) @binding(2) var<storage, read> joints: array<mat4x4f>;
        @group(0) @binding(3) var<storage, read> deltas: array<vec4f>;
        @group(0) @binding(4) var<storage, read> weights: array<f32>;
        @group(0) @binding(5) var shadowMap: texture_depth_2d_array;
        @group(0) @binding(6) var shadowSampler: sampler_comparison;
        @group(0) @binding(7) var specularEnv: texture_cube<f32>;
        @group(0) @binding(8) var envSampler: sampler;
        @group(0) @binding(9) var brdfLut: texture_2d<f32>;
        // Draws index persistent object slots through this list (firstInstance points into it).
        @group(0) @binding(10) var<storage, read> instances: array<u32>;
        // Copy of the opaque scene, refracted by transmissive materials (and the water).
        @group(0) @binding(11) var opaqueScene: texture_2d<f32>;
        // Point-light cube shadows: six layers per light, in the order of pointShadows.
        @group(0) @binding(12) var pointShadowMap: texture_depth_2d_array;
        // Spot-light shadows: one layer per light, in the order of spotShadows.
        @group(0) @binding(13) var spotShadowMap: texture_depth_2d_array;
        // Local (point and spot) lights and their clusters, built in C# (LightClusters): one word per cluster (list offset
        // << 8 | count), then the lists of indices into localLights.
        @group(0) @binding(14) var<storage, read> localLights: array<Light>;
        @group(0) @binding(15) var<storage, read> clusters: array<u32>;

        struct VIn {
          @location(0) position: vec3f, @location(1) normal: vec3f, @location(2) uv: vec4f, // TEXCOORD_0 in xy, TEXCOORD_1 in zw
          @location(3) color: vec4f, @location(4) joints: vec4f, @location(5) weights: vec4f,
          @location(6) tangent: vec4f, // w is the bitangent sign; all zeros without a TANGENT attribute
          @builtin(instance_index) instance: u32, @builtin(vertex_index) vertex: u32,
        };

        // Morph targets, then skinning, then the model matrix (glTF order). Returns the world position, the skinned
        // normal and the skinned tangent (both still in model space).
        // 1 when nothing drawn with the pipeline deforms (ShaderFeatures.StillVertices): the compiler removes the rest.
        override stillVertices: u32 = 0u;
        fn deform(v: VIn, o: Object) -> array<vec4f, 3> {
          if (stillVertices != 0u) {
            return array<vec4f, 3>(o.model * vec4f(v.position, 1.0), vec4f(v.normal, 0.0), vec4f(v.tangent.xyz, 0.0));
          }
          var pos = vec4f(v.position, 1.0);
          var nrm = vec4f(v.normal, 0.0);
          var tan = vec4f(v.tangent.xyz, 0.0);
          let count = o.info2.x;
          for (var t = 0u; t < o.info.w; t++) {
            let w = weights[o.info2.y + t];
            let base = o.info.z + t * 2u * count;
            pos = pos + vec4f(deltas[base + v.vertex].xyz * w, 0.0);
            nrm = nrm + vec4f(deltas[base + count + v.vertex].xyz * w, 0.0);
          }
          if (o.info.y == 1u) {
            let j = vec4u(v.joints) + vec4u(o.info.x);
            let skin = joints[j.x] * v.weights.x + joints[j.y] * v.weights.y + joints[j.z] * v.weights.z + joints[j.w] * v.weights.w;
            pos = skin * pos;
            nrm = skin * nrm;
            tan = skin * tan;
          }
          var world = o.model * pos;
          if (o.wind.x > 0.0 || o.wind.w > 0.0) { world = vec4f(sway(world.xyz, o.wind), 1.0); }
          if (g.pressParams.x > 0.0 && o.info2.z != 0u) { world.y -= pressDrop(world.xyz, bitcast<f32>(o.info2.z)); }
          if (o.info2.w != 0u) { world.y -= coverDrop(world.xyz, unpack2x16float(o.info2.w), v.uv.z); }
          return array<vec4f, 3>(world, nrm, tan);
        }

        // How far ground cover sinks near the end of its range (Material.GroundCoverRange), so tiles do not end on a line.
        // A negative second value is the inner range (Material.GroundCoverInnerRange): blades then shrink towards their own
        // root, from their height above it, and stay at 76% inside that range. A negative range is a far layer, which grows
        // from its roots up to the second value (Material.GroundCoverStart).
        fn coverDrop(p: vec3f, cover: vec2f, height: f32) -> f32 {
          let center = select(g.cameraPos.xz, g.pressParams.yz, g.pressParams.w > 0.0);
          let away = distance(p.xz, center);
          if (cover.x < 0.0) {
            return height * (1.0 - smoothstep(cover.y * 0.64, cover.y, away) * (1.0 - smoothstep(-cover.x * 0.76, -cover.x, away)));
          }
          let gone = smoothstep(cover.x * 0.64, cover.x, away);
          if (cover.y < 0.0) { return height * (1.0 - (1.0 - gone) * mix(0.76, 1.0, smoothstep(-cover.y * 0.72, -cover.y, away))); }
          return cover.y * gone;
        }

        // How far a point sinks under the strongest ground press over it (GroundPress in C#).
        fn pressDrop(p: vec3f, response: f32) -> f32 {
          var drop = 0.0;
          for (var i = 0u; i < u32(g.pressParams.x); i++) {
            let press = g.presses[i];
            let d = p - press.xyz;
            if (abs(d.x) > 0.31 || abs(d.z) > 0.31 || d.y <= 0.0 || d.y > 0.5) { continue; }
            let turn = fract(press.w) * 6.2831853;
            let along = (d.x * sin(turn) + d.z * cos(turn)) / 0.31;
            let across = (d.x * cos(turn) - d.z * sin(turn)) / 0.23;
            let load = floor(press.w) / 255.0 * clamp((1.0 - along * along - across * across) * 1.7, 0.0, 1.0);
            drop = max(drop, d.y * load);
          }
          return drop * response;
        }

        // Same expression as Wind.GustFactor in C#: two travelling sines along the wind direction.
        fn gust(p: vec3f) -> f32 {
          let speed = length(g.wind.xyz);
          if (speed < 1e-4) { return 0.0; }
          let dir = g.wind.xyz / speed;
          let along = dot(p, dir);
          let phase = 6.2831853 * g.windParams.y * (g.wind.w % 3600.0);
          return 1.0 + g.windParams.x * (0.6 * sin(phase - along * 0.15) + 0.4 * sin(2.3 * phase + 1.7 - along * 0.31));
        }

        // Bend grows with the square of the height above the plant base; leaves add a small flutter.
        fn sway(p: vec3f, w: vec4f) -> vec3f {
          let h = clamp((p.y - w.y) / max(w.z, 0.01), 0.0, 1.0);
          let bend = h * h;
          let velocity = g.wind.xyz * gust(p);
          var offset = velocity * (w.x * bend * 0.025 * w.z);
          let flutter = sin(g.wind.w * 7.3 + dot(p, vec3f(3.1, 1.7, 2.3))) * 0.004 * length(velocity) * w.w * h;
          offset += vec3f(flutter, flutter * 0.6, flutter * 0.8);
          offset.y -= length(offset.xz) * 0.25 * bend; // keep the length roughly constant
          return p + offset;
        }

        fn rotateY(d: vec3f, angle: f32) -> vec3f {
          let c = cos(angle); let s = sin(angle);
          return vec3f(c * d.x + s * d.z, d.y, -s * d.x + c * d.z);
        }

        fn irradianceSH(n: vec3f) -> vec3f {
          let c = g.sh;
          return max(c[0].rgb * 0.282095 + c[1].rgb * (0.488603 * n.y) + c[2].rgb * (0.488603 * n.z) + c[3].rgb * (0.488603 * n.x)
            + c[4].rgb * (1.092548 * n.x * n.y) + c[5].rgb * (1.092548 * n.y * n.z) + c[6].rgb * (0.315392 * (3.0 * n.z * n.z - 1.0))
            + c[7].rgb * (1.092548 * n.x * n.z) + c[8].rgb * (0.546274 * (n.x * n.x - n.y * n.y)), vec3f(0.0));
        }

        // Diffuse irradiance / π along n (already rotated into the environment's frame): the roughness-1 mip of the
        // specular cube. GGX at roughness 1 has a constant D, so with N = V = R its prefilter is exactly the cosine-weighted
        // mean of the radiance. SH9 (irradianceSH) rings on high-contrast maps: 15% too bright facing the camera in the
        // Render Fidelity lightroom.
        fn irradianceIbl(n: vec3f) -> vec3f {
          return textureSampleLevel(specularEnv, envSampler, n, g.ibl.y).rgb;
        }

        // Cascaded lookup: the cascade is picked by distance to the camera; inside the band before its split it cross-fades
        // into the next cascade (the last one fades out), so no seam shows where the resolution changes.
        fn shadow(world: vec3f, n: vec3f) -> f32 {
          if (g.shadowParams.w < 0.5) { return 1.0; }
          let pick = cascadePick(world);
          if (pick.x < 0.0) { return 1.0; }
          let c = u32(pick.x);
          var lit = shadowCascade(c, world, n);
          if (pick.y > 0.0) {
            var next = 1.0;
            if (c + 1u < u32(g.shadowParams.y)) { next = shadowCascade(c + 1u, world, n); }
            lit = mix(lit, next, pick.y);
          }
          return lit;
        }

        // Cascade of a point (x, negative beyond the last split) and its cross-fade weight into the next one (y).
        fn cascadePick(world: vec3f) -> vec2f {
          let count = u32(g.shadowParams.y);
          let distanceToCamera = distance(world, g.cameraPos.xyz);
          var c = 0u;
          loop {
            if (c + 1u >= count || distanceToCamera <= g.cascadeInfo[c].x) { break; }
            c += 1u;
          }
          let split = g.cascadeInfo[c].x;
          if (distanceToCamera > split) { return vec2f(-1.0, 0.0); }
          let band = g.cascadeInfo[c].z;
          var fade = 0.0;
          if (band > 0.0 && distanceToCamera > split - band) { fade = smoothstep(split - band, split, distanceToCamera); }
          return vec2f(f32(c), fade);
        }

        // Map coordinates of a point in cascade c: uv, depth, and w 1 inside the cascade's square (0 outside).
        fn cascadeCoord(c: u32, world: vec3f, n: vec3f) -> vec4f {
          let p = g.cascades[c] * vec4f(world + n * g.cascadeInfo[c].y, 1.0);
          let ndc = p.xyz / p.w;
          let uv = vec2f(ndc.x * 0.5 + 0.5, 0.5 - ndc.y * 0.5);
          let outside = any(uv < vec2f(0.0)) || any(uv > vec2f(1.0)) || ndc.z > 1.0;
          return vec4f(uv, ndc.z, select(1.0, 0.0, outside));
        }

        // 3x3 PCF in one layer of the cascade array; outside the cascade's square the point is lit. The nine bilinear
        // comparisons weigh a 4x4 texel block by (1-f, 1, 1, f) per axis, so four taps placed between texel pairs give the same sum.
        fn shadowCascade(c: u32, world: vec3f, n: vec3f) -> f32 {
          let q = cascadeCoord(c, world, n);
          if (q.w < 0.5) { return 1.0; }
          let texel = g.shadowParams.z;
          let at = q.xy / texel - 0.5;
          let f = fract(at);
          let near = 2.0 - f;
          let far = 1.0 + f;
          let a = (floor(at) - 0.5 + 1.0 / near) * texel;
          let b = (floor(at) + 1.5 + f / far) * texel;
          let depth = q.z - g.shadowParams.x;
          let sum = near.x * near.y * textureSampleCompareLevel(shadowMap, shadowSampler, a, i32(c), depth)
            + far.x * near.y * textureSampleCompareLevel(shadowMap, shadowSampler, vec2f(b.x, a.y), i32(c), depth)
            + near.x * far.y * textureSampleCompareLevel(shadowMap, shadowSampler, vec2f(a.x, b.y), i32(c), depth)
            + far.x * far.y * textureSampleCompareLevel(shadowMap, shadowSampler, b, i32(c), depth);
          return sum / 9.0;
        }

        // Point-light cube shadow: the face is the major axis of the light-to-point vector, projected with that face's
        // matrix from C#. Faces are a few texels wider than 90 degrees, so the filter stays inside one layer.
        fn pointShadow(slot: u32, lightPos: vec3f, world: vec3f, n: vec3f, fine: bool) -> f32 {
          let q = pointCoord(slot, lightPos, world, n);
          if (q.w < 0.0) { return 1.0; }
          return localFilter(pointShadowMap, q.xy, i32(q.w), q.z, g.pointShadowParams.z, fine);
        }

        // Map coordinates of a point in a point light's cube: uv, compared depth and the layer (w, negative: not shadowed).
        fn pointCoord(slot: u32, lightPos: vec3f, world: vec3f, n: vec3f) -> vec4f {
          if (slot >= u32(g.pointShadowParams.x)) { return vec4f(-1.0); }
          let d = world - lightPos;
          let a = abs(d);
          var face = select(5u, 4u, d.z > 0.0);
          if (a.x >= a.y && a.x >= a.z) { face = select(1u, 0u, d.x > 0.0); } else if (a.y >= a.z) { face = select(3u, 2u, d.y > 0.0); }
          // A texel's width in metres grows with the distance along the face axis.
          let receiver = localReceiver(world, n, lightPos, g.pointShadowParams.w * max(a.x, max(a.y, a.z)));
          let projection = g.pointShadows[slot * 6u + face];
          let p = projection * vec4f(receiver[0], 1.0);
          let q = projection * vec4f(receiver[1], 1.0);
          if (p.w <= 0.0 || q.w <= 0.0) { return vec4f(-1.0); }
          let depth = q.z / q.w;
          if (depth > 1.0) { return vec4f(-1.0); }
          return vec4f(p.x / p.w * 0.5 + 0.5, 0.5 - p.y / p.w * 0.5, depth, f32(slot * 6u + face));
        }

        // Spot-light shadow: one perspective layer through the cone.
        fn spotShadow(slot: u32, light: Light, world: vec3f, n: vec3f, fine: bool) -> f32 {
          let q = spotCoord(slot, light, world, n);
          if (q.w < 0.0) { return 1.0; }
          return localFilter(spotShadowMap, q.xy, i32(slot), q.z, g.spotShadowParams.z, fine);
        }

        // Map coordinates of a point in a spot light's layer: uv, compared depth and w 1 (negative: not shadowed).
        fn spotCoord(slot: u32, light: Light, world: vec3f, n: vec3f) -> vec4f {
          if (slot >= u32(g.spotShadowParams.x)) { return vec4f(-1.0); }
          let receiver = localReceiver(world, n, light.position.xyz, light.cone.w * max(dot(world - light.position.xyz, light.direction.xyz), 0.0));
          let projection = g.spotShadows[slot];
          let p = projection * vec4f(receiver[0], 1.0);
          let q = projection * vec4f(receiver[1], 1.0);
          if (p.w <= 0.0 || q.w <= 0.0) { return vec4f(-1.0); }
          let depth = q.z / q.w;
          let uv = vec2f(p.x / p.w * 0.5 + 0.5, 0.5 - p.y / p.w * 0.5);
          if (any(uv < vec2f(0.0)) || any(uv > vec2f(1.0)) || depth > 1.0) { return vec4f(-1.0); }
          return vec4f(uv, depth, 1.0);
        }

        // Receiver points for a local-light shadow lookup, from the texel width at the point (m): [0] lifted along the
        // normal (more at grazing angles), where the map is read, and [1] that point moved towards the light by a
        // slope-scaled bias, whose depth is compared. Biases in metres along the light ray stay valid with perspective depth.
        fn localReceiver(world: vec3f, n: vec3f, lightPos: vec3f, texelWorld: f32) -> array<vec3f, 2> {
          let l = normalize(lightPos - world);
          let nl = select(1.0, clamp(dot(n, l), 0.0, 1.0), dot(n, n) > 0.5);
          let sine = sqrt(max(1.0 - nl * nl, 0.0));
          let slope = min(sine / max(nl, 1e-3), 4.0);
          let lifted = world + n * (g.localShadowBias.z * texelWorld * sine);
          return array<vec3f, 2>(lifted, lifted + l * (texelWorld * (g.localShadowBias.x + g.localShadowBias.y * slope)));
        }
        """ + "\n\n" + filter + "\n\n" + """
        // Local lights reaching a point: (first, count, listed). A listed range indexes the cluster lists; otherwise (the
        // mirror pass, whose view has no clusters) it covers the whole local light array.
        fn localRange(world: vec3f) -> vec3u {
          let total = u32(g.clusterParams.w);
          if (total == 0u) { return vec3u(0u); }
          if (g.clusterDepth.z < 0.5) { return vec3u(0u, total, 0u); }
          let clip = g.viewProj * vec4f(world, 1.0);
          if (clip.w <= 0.0) { return vec3u(0u); }
          let tiles = g.clusterParams.xy;
          let cell = clamp(floor((clip.xy / clip.w * 0.5 + 0.5) * tiles), vec2f(0.0), tiles - 1.0);
          let slice = floor(log(max(clip.w, g.clusterDepth.x) / g.clusterDepth.x) * g.clusterDepth.y);
          if (slice >= g.clusterParams.z) { return vec3u(0u); }
          let word = clusters[u32(cell.x) + u32(tiles.x) * (u32(cell.y) + u32(tiles.y) * u32(slice))];
          return vec3u(word >> 8u, word & 255u, 1u);
        }

        fn localLight(range: vec3u, k: u32) -> Light {
          if (range.z == 1u) { return localLights[clusters[range.x + k]]; }
          return localLights[range.x + k];
        }

        // Direction to a light and its radiance at a point ([0], [1]): inverse-square falloff (never closer than
        // sqrt(nearest)), the glTF range window and the spot cone.
        fn incident(light: Light, p: vec3f, nearest: f32) -> array<vec3f, 2> {
          if (light.position.w == 0.0) { return array<vec3f, 2>(-light.direction.xyz, light.color.rgb); }
          let toLight = light.position.xyz - p;
          let dist = length(toLight);
          let l = toLight / max(dist, 1e-4);
          var attenuation = 1.0 / max(dist * dist, nearest);
          if (light.direction.w > 0.0) { attenuation *= pow(clamp(1.0 - pow(dist / light.direction.w, 4.0), 0.0, 1.0), 2.0); }
          if (light.position.w == 2.0) { attenuation *= smoothstep(light.cone.x, light.color.w, dot(light.direction.xyz, -l)); }
          return array<vec3f, 2>(l, light.color.rgb * attenuation);
        }

        // Shadow visibility of directional light i at a point: the cascades for the shadow light, else none.
        fn lightShadow(i: u32, world: vec3f, n: vec3f) -> f32 {
          if (i32(i) == i32(g.params.w)) { return shadow(world, n); }
          return 1.0;
        }

        // Shadow visibility of a point or spot light (its slots are in cone.y and cone.z). fine: filtered lookup for
        // surfaces; fog marching takes one tap per step.
        fn localShadow(light: Light, world: vec3f, n: vec3f, fine: bool) -> f32 {
          if (light.position.w == 1.0 && light.cone.y > 0.5) { return pointShadow(u32(light.cone.y + 0.5) - 1u, light.position.xyz, world, n, fine); }
          if (light.position.w == 2.0 && light.cone.z > 0.5) { return spotShadow(u32(light.cone.z + 0.5) - 1u, light, world, n, fine); }
          return 1.0;
        }

        """;
}
