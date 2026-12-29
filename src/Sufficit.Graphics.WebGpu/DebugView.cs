namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// What the scene shader writes instead of the lit colour (<see cref="SceneLighting.DebugView"/>). Channel and geometry
/// views follow the glTF Sample Renderer's debug outputs (named in each member), so a model can be compared channel by
/// channel with the reference implementation. They skip tone mapping, fog, ambient occlusion and bloom: what is on
/// screen is the value itself (colours sRGB-encoded, scalars and vectors raw, vectors mapped from [-1, 1] to [0, 1]).
/// The lighting views keep the normal output. Water and rain keep their own shading. Values are stable.
/// </summary>
public enum DebugView
{
    /// <summary>Normal shading.</summary>
    None = 0,
    /// <summary>Base colour times vertex colour, sRGB-encoded ("Base Color").</summary>
    BaseColor = 1,
    /// <summary>Alpha (coverage) as grey ("Alpha").</summary>
    Alpha = 2,
    /// <summary>Metalness as grey ("Metallic").</summary>
    Metallic = 3,
    /// <summary>Perceptual roughness of the material, before specular anti-aliasing and wetness ("Roughness").</summary>
    Roughness = 4,
    /// <summary>Ambient occlusion with its strength applied, 1 without a map ("Occlusion").</summary>
    Occlusion = 5,
    /// <summary>Emissive colour with its strength, sRGB-encoded and clamped ("Emissive").</summary>
    Emissive = 6,
    /// <summary>World-space shading normal (normal map applied, facing the viewer) ("Shading Normal").</summary>
    ShadingNormal = 7,
    /// <summary>World-space interpolated vertex normal ("Geometry Normal").</summary>
    GeometryNormal = 8,
    /// <summary>World-space tangent: the TANGENT attribute, or the frame derived from UV derivatives ("Geometry Tangent").</summary>
    Tangent = 9,
    /// <summary>World-space bitangent ("Geometry Bitangent").</summary>
    Bitangent = 10,
    /// <summary>First texture coordinate set, wrapped to [0, 1) in red and green ("Texture Coordinates 0").</summary>
    Uv0 = 11,
    /// <summary>Second texture coordinate set (the first when the mesh has only one) ("Texture Coordinates 1").</summary>
    Uv1 = 12,
    /// <summary>Lighting from punctual lights only (with their shadows), tone mapped as usual.</summary>
    DirectOnly = 13,
    /// <summary>Image-based (or hemispheric) ambient lighting only, tone mapped as usual.</summary>
    IblOnly = 14,
    /// <summary>
    /// The directional-shadow cascade of each pixel (red, green, blue, yellow from near to far; blended in the transition
    /// bands; grey beyond the shadow distance or without shadows), darkened where the pixel is in shadow.
    /// </summary>
    ShadowCascades = 15,
    /// <summary>
    /// Local (point and spot) lights reaching each pixel's cluster as a heat map: dark blue for none, through green and
    /// yellow, to red at 16 or more. Grey when the scene has no local lights.
    /// </summary>
    LightClusters = 16,
    /// <summary>
    /// Triangle edges over flat grey faces lit by their facing: hidden edges stay hidden, cut-outs keep their holes. The
    /// meshes are uploaded again without shared vertices while this view is on (WebGPU has no polygon mode; the shader
    /// reads barycentric coordinates instead of drawing lines), so switching to and from it reloads the scene's buffers.
    /// </summary>
    Wireframe = 17,
    /// <summary>
    /// How many surfaces each pixel shaded, as a heat map: dark blue for one, through green and yellow, to red at eight or
    /// more; the background stays. Every pipeline is created again with additive blending and no depth test while this
    /// view is on, so hidden surfaces count too.
    /// </summary>
    Overdraw = 18,
    /// <summary>
    /// Normal shading without the directional-shadow lookup in the scene shader; the shadow maps are still drawn and the fog
    /// still reads them. The difference in the opaque stage's GPU time against <see cref="None"/> is the cost of the lookup.
    /// </summary>
    SunUnshadowed = 19,

    /// <summary>
    /// Normal shading without the image-based ambient lookups (hemispheric ambient instead, black when the scene has lights).
    /// The shader is the same one as <see cref="None"/>, so the difference in the opaque stage's GPU time is their cost.
    /// </summary>
    AmbientUnsampled = 20,
}
