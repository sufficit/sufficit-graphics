using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Compile-time specialisation of the scene shader (the WGSL override <c>features</c>). Each bit keeps a part of the
/// fragment shader; a pipeline is compiled with the bits its material needs (<see cref="ShaderFeatureSet.Of"/>, in the
/// pipeline key) or-ed with the bits the scene needs (<see cref="ShaderFeatureSet.OfScene"/>, header word 41 of the frame packet), and the
/// code behind a clear bit is removed by the shader compiler. Mobile GPUs size registers for the largest path of a
/// shader whether it runs or not: on a Mali-G72 the unexecuted local-light loop alone tripled the cost of every pixel
/// (C21 in docs/activities/202612010100-mobile-performance.md). A clear bit must only drop code that would have no
/// effect. The WGSL default is <see cref="All"/>, which the reflection pipelines and the shadow entry points keep.
/// </summary>
[Flags]
internal enum ShaderFeatures : uint
{
    /// <summary>Nothing beyond core metallic-roughness shading.</summary>
    None = 0,
    /// <summary>Alpha cut-out (<see cref="AlphaMode.Mask"/>): the discard or alpha-to-coverage path.</summary>
    Mask = 1 << 0,
    /// <summary>The mirror clip plane (only reflection pipelines, which keep every bit).</summary>
    ClipPlane = 1 << 1,
    /// <summary>At least one extension texture slot has a unit (otherwise every extension slot reads 1).</summary>
    ExtensionTextures = 1 << 2,
    /// <summary>KHR_materials_transmission (and volume, dispersion): the refracted opaque scene.</summary>
    Transmission = 1 << 3,
    /// <summary>KHR_materials_diffuse_transmission.</summary>
    DiffuseTransmission = 1 << 4,
    /// <summary>KHR_materials_clearcoat.</summary>
    Clearcoat = 1 << 5,
    /// <summary>KHR_materials_sheen.</summary>
    Sheen = 1 << 6,
    /// <summary>KHR_materials_iridescence.</summary>
    Iridescence = 1 << 7,
    /// <summary>KHR_materials_anisotropy.</summary>
    Anisotropy = 1 << 8,
    /// <summary>A layered terrain material (<see cref="Material.Terrain"/>, C30): the layer blend.</summary>
    Terrain = 1 << 9,
    /// <summary>
    /// A terrain material whose layers have normal maps, at <see cref="TerrainQuality.High"/> (C31): the normal map samples
    /// (core slot 4 and the extension slots of layers 1 to 3) and the normal blend.
    /// </summary>
    TerrainNormals = 1 << 10,
    /// <summary>A terrain material above <see cref="TerrainQuality.Low"/> (C31): height blending of the layers.</summary>
    TerrainHeight = 1 << 11,
    /// <summary>
    /// The part never deforms: no morph targets, skin, wind, press or ground cover. The executors hand it to the vertex
    /// stage as <c>stillVertices</c>, whose default keeps the deformation, so older captures without the bit still deform.
    /// </summary>
    StillVertices = 1 << 12,
    /// <summary>Scene: visible point or spot lights (the clustered light loop).</summary>
    LocalLights = 1 << 16,
    /// <summary>Scene: spot or point-light shadow maps are resident.</summary>
    LocalShadows = 1 << 17,
    /// <summary>Scene: transmissive shadow tint layers are resident.</summary>
    ShadowTint = 1 << 18,
    /// <summary>Scene: a <see cref="DebugView"/> other than none.</summary>
    DebugViews = 1 << 19,
    /// <summary>Use the core map bits. Older capture pipeline keys omit this bit and keep all core reads.</summary>
    CoreMapSpecialization = 1 << 20,
    /// <summary>A base color map is bound.</summary>
    BaseColorMap = 1 << 21,
    /// <summary>A metallic-roughness map is bound.</summary>
    MetallicRoughnessMap = 1 << 22,
    /// <summary>A tangent-space normal map is bound.</summary>
    NormalMap = 1 << 23,
    /// <summary>An occlusion map is bound.</summary>
    OcclusionMap = 1 << 24,
    /// <summary>An emissive map is bound.</summary>
    EmissiveMap = 1 << 25,
    /// <summary>
    /// Scene: a directional light has cascaded shadows. It follows the setup, not the casters in view, so it does not change
    /// while the camera moves.
    /// </summary>
    SunShadows = 1 << 26,
    /// <summary>Everything (the WGSL default).</summary>
    All = 0xFFFFFFFF,
}
