namespace Sufficit.Graphics.WebGpu;

internal static partial class WgslShaders
{
    // KHR extension maps: slots 5 and up share five texture units, each with its own sampler. C# assigns the units
    // (m.slots[i].v.w, -1 for none), so a material binds at most five extension images.
    private const string Extensions = """
        @group(1) @binding(7) var ext0: texture_2d<f32>;
        @group(1) @binding(8) var ext1: texture_2d<f32>;
        @group(1) @binding(9) var ext2: texture_2d<f32>;
        @group(1) @binding(10) var ext3: texture_2d<f32>;
        @group(1) @binding(11) var ext4: texture_2d<f32>;
        @group(1) @binding(12) var extSampler0: sampler;
        @group(1) @binding(13) var extSampler1: sampler;
        @group(1) @binding(14) var extSampler2: sampler;
        @group(1) @binding(15) var extSampler3: sampler;
        @group(1) @binding(16) var extSampler4: sampler;

        // Samples an extension slot through its unit; untextured slots read 1 (factors stay as they are). The unit comes
        // from the material uniform, so the branch is uniform: call this before any discard.
        fn extSample(slot: u32, uv: vec4f) -> vec4f {
          if (!feature(F_EXTENSION_TEXTURES)) { return vec4f(1.0); }
          return extUnit(slot, uv);
        }

        // The extension slots a terrain material uses (MaterialBlock.TerrainSlot): the normal maps of layers 1 to 3 and the
        // splat. A terrain pipeline has no F_EXTENSION_TEXTURES, so every other slot costs it nothing (C31: on a Mali-G72
        // the eleven unused lookups were a quarter of the terrain's frame).
        fn extSampleTerrainNormal(slot: u32, uv: vec4f) -> vec4f {
          if (!feature(F_EXTENSION_TEXTURES) && !feature(F_TERRAIN_NORMALS)) { return vec4f(1.0); }
          return extUnit(slot, uv);
        }

        fn extSampleTerrainSplat(slot: u32, uv: vec4f) -> vec4f {
          if (!feature(F_EXTENSION_TEXTURES) && !feature(F_TERRAIN)) { return vec4f(1.0); }
          return extUnit(slot, uv);
        }

        fn extUnit(slot: u32, uv: vec4f) -> vec4f {
          let unit = i32(m.slots[slot].v.w);
          let p = slotUv(slot, uv);
          switch unit {
            case 0: { return textureSample(ext0, extSampler0, p); }
            case 1: { return textureSample(ext1, extSampler1, p); }
            case 2: { return textureSample(ext2, extSampler2, p); }
            case 3: { return textureSample(ext3, extSampler3, p); }
            case 4: { return textureSample(ext4, extSampler4, p); }
            default: { return vec4f(1.0); }
          }
        }

        fn hasExt(slot: u32) -> bool { return feature(F_EXTENSION_TEXTURES) && m.slots[slot].v.w > -0.5; }

        """;
}
