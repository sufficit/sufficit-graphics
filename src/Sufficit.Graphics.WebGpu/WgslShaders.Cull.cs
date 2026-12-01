namespace Sufficit.Graphics.WebGpu;

internal static partial class WgslShaders
{
    // Shared by the culling pass and the scene's vertex stage (GpuInstanceSets): a set entry and the fade, which must
    // equal NodeInstances.Fade in C#.
    private const string CullCommon = """
        // One GPU-culled set (GpuInstanceSets.Finish): ids x first record, y instances, z object slot, w flags (1 main list,
        // 2 shadow list); lists x main region, y main argument record, z shadow region, w shadow argument record; the local
        // culling sphere; distances x draw distance (0: none), y fade width, z shadow distance; the plant box the wind bends
        // (local); index x the set's index (the culling pass writes it into the instance list).
        struct CullSet { ids: vec4u, lists: vec4u, sphere: vec4f, distances: vec4f, plantMin: vec4f, plantMax: vec4f, index: vec4u, pad: vec4u };

        // NodeInstances.Fade: 1 up to the fade band, then a smoothstep down to 0 at the draw distance.
        fn cullFade(dist: f32, d: vec4f) -> f32 {
          if (d.x <= 0.0 || d.y <= 0.0) { return 1.0; }
          let t = clamp((dist - (d.x - d.y)) / d.y, 0.0, 1.0);
          return 1.0 - t * t * (3.0 - 2.0 * t);
        }

        """;

    // The scene's side: an instance list entry with the top bit set names a set and an instance; its object is the set's
    // object (wind words) with the model, normal matrix and wind base built from the instance's record, as the CPU path
    // builds them in C# (PartCollector).
    private const string CulledVertex = CullCommon + """
        @group(0) @binding(17) var<storage, read> cullSets: array<CullSet>;
        // World matrix per instance: three vec4 holding the first three columns of the C# matrix with its translation in w.
        @group(0) @binding(18) var<storage, read> cullRecords: array<vec4f>;

        fn instanceObject(index: u32) -> Object {
          let entry = instances[index];
          if (entry < 0x80000000u) { return objects[entry]; }
          let cs = cullSets[(entry >> 20u) & 0x7FFu];
          let r = (cs.ids.x + (entry & 0xFFFFFu)) * 3u;
          let c0 = cullRecords[r];
          let c1 = cullRecords[r + 1u];
          let c2 = cullRecords[r + 2u];
          let origin = vec3f(c0.w, c1.w, c2.w);
          let fade = cullFade(length(origin - g.cameraPos.xyz), cs.distances);
          let a0 = c0.xyz * fade;
          let a1 = c1.xyz * fade;
          let a2 = c2.xyz * fade;
          var o = objects[cs.ids.z];
          o.model = mat4x4f(vec4f(a0, 0.0), vec4f(a1, 0.0), vec4f(a2, 0.0), vec4f(origin, 1.0));
          // Inverse transpose of the 3x3 part: its cofactors over the determinant.
          let n0 = cross(a1, a2);
          let n1 = cross(a2, a0);
          let n2 = cross(a0, a1);
          let det = dot(a0, n0);
          o.normal = mat4x4f(vec4f(n0 / det, 0.0), vec4f(n1 / det, 0.0), vec4f(n2 / det, 0.0), vec4f(0.0, 0.0, 0.0, 1.0));
          // Wind base and height: the plant box through the instance (BoundingBox.Transform, vertical axis only).
          let centre = (cs.plantMin.xyz + cs.plantMax.xyz) * 0.5;
          let extent = (cs.plantMax.xyz - cs.plantMin.xyz) * 0.5;
          let cy = centre.x * a0.y + centre.y * a1.y + centre.z * a2.y + origin.y;
          let ey = abs(a0.y) * extent.x + abs(a1.y) * extent.y + abs(a2.y) * extent.z;
          o.wind = vec4f(o.wind.x, cy - ey, max(0.01, 2.0 * ey), o.wind.w);
          return o;
        }

        """;

    /// <summary>
    /// The culling compute pass (C29): one invocation per instance of a set. An instance with a zero scale is hidden; one
    /// whose origin is at or beyond the draw distance is culled; the main list keeps what the camera frustum may see (a
    /// sphere through the instance, shrunk by the fade), the shadow list what lies within the shadow distance. Each visible
    /// instance takes the next place of its list (an atomic count in the indirect arguments) in the instance list.
    /// </summary>
    internal static string Cull => field ??= """
        struct Light { position: vec4f, direction: vec4f, color: vec4f, cone: vec4f };
        """ + "\n" + GlobalsLayout.Wgsl + CullCommon + """
        @group(0) @binding(0) var<uniform> g: Globals;
        @group(0) @binding(1) var<uniform> cs: CullSet;
        @group(0) @binding(2) var<storage, read> cullRecords: array<vec4f>;
        @group(0) @binding(3) var<storage, read_write> instanceList: array<u32>;
        @group(0) @binding(4) var<storage, read_write> drawArgs: array<atomic<u32>>;

        // Row k of the view-projection (WGSL matrices are column-major): a clip-space plane.
        fn clipRow(k: u32) -> vec4f { return vec4f(g.viewProj[0][k], g.viewProj[1][k], g.viewProj[2][k], g.viewProj[3][k]); }

        fn outside(p: vec4f, c: vec3f, r: f32) -> bool { return dot(p.xyz, c) + p.w < -r * length(p.xyz); }

        @compute @workgroup_size(64) fn cull(@builtin(global_invocation_id) id: vec3u) {
          let i = id.x;
          if (i >= cs.ids.y) { return; }
          let r = (cs.ids.x + i) * 3u;
          let c0 = cullRecords[r];
          let c1 = cullRecords[r + 1u];
          let c2 = cullRecords[r + 2u];
          let scale = max(length(c0.xyz), max(length(c1.xyz), length(c2.xyz)));
          if (scale <= 0.0) { return; }
          let origin = vec3f(c0.w, c1.w, c2.w);
          let dist = length(origin - g.cameraPos.xyz);
          if (cs.distances.x > 0.0 && dist >= cs.distances.x) { return; }
          let fade = cullFade(dist, cs.distances);
          let centre = (cs.sphere.x * c0.xyz + cs.sphere.y * c1.xyz + cs.sphere.z * c2.xyz) * fade + origin;
          let radius = cs.sphere.w * scale * fade;
          let entry = 0x80000000u | (cs.index.x << 20u) | i;
          let w = clipRow(3u);
          let x = clipRow(0u);
          let y = clipRow(1u);
          let seen = !(outside(w, centre, radius) || outside(w + x, centre, radius) || outside(w - x, centre, radius)
            || outside(w + y, centre, radius) || outside(w - y, centre, radius));
          if (seen) {
            let k = atomicAdd(&drawArgs[cs.lists.y * 5u + 1u], 1u);
            instanceList[cs.lists.x + k] = entry;
          }
          if ((cs.ids.w & 2u) != 0u && (cs.distances.z <= 0.0 || dist - radius <= cs.distances.z)) {
            let k = atomicAdd(&drawArgs[cs.lists.w * 5u + 1u], 1u);
            instanceList[cs.lists.z + k] = entry;
          }
        }
        """;
}
