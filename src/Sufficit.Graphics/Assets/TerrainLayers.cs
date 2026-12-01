namespace Sufficit.Graphics.Assets;

/// <summary>
/// A layered terrain material (<see cref="Material.Terrain"/>): up to <see cref="MaxLayers"/> tiling layers blended per
/// pixel by the weights of a small splat texture, so a heightfield chunk sends its own low-resolution splat map and shares
/// the layer textures with every other chunk, instead of a large texture composed on the CPU per chunk.
/// </summary>
/// <remarks>
/// <para>The splat is read with the mesh's <c>TEXCOORD_0</c> (and its own <see cref="TextureReference.Transform"/>): red,
/// green, blue and alpha are the weights of layers 0 to 3 (normalised per pixel; without a splat, layer 0 covers
/// everything). Give its texture a clamp-to-edge sampler so chunk borders do not blend with the opposite edge. Each layer
/// tiles its textures <see cref="TerrainLayer.Scale"/> times across <c>TEXCOORD_0</c>.</para>
/// <para>The four base colour maps and the first normal map share the sampler of layer 0's base colour texture (use
/// repeat wrapping); the splat and the other normal maps keep their own. Material factors still apply: the base colour
/// factor and vertex colours multiply the blend, emissive and alpha mode work as usual, while the metallic-roughness,
/// occlusion and KHR extension maps are not used. This is an extension of the scene model, not of glTF: the glTF writer
/// ignores it (the material is written with its plain factors).</para>
/// </remarks>
public sealed class TerrainLayers
{
    /// <summary>Layers one draw blends; use more materials (one per chunk) for more kinds of ground.</summary>
    public const int MaxLayers = 4;

    /// <summary>Weights of layers 0 to 3 in red, green, blue and alpha (linear), or null for layer 0 only.</summary>
    public TextureReference? Splat { get; set; }

    /// <summary>The layers, at most <see cref="MaxLayers"/> (extra ones are ignored).</summary>
    public List<TerrainLayer> Layers { get; } = [];

    /// <summary>
    /// Height-based blending: the width of the transition, in the units of the layers' heights (base colour alpha times
    /// <see cref="TerrainLayer.HeightScale"/> plus <see cref="TerrainLayer.HeightOffset"/>). Where weights mix, the higher
    /// layer wins within this depth, so stones poke through sand instead of fading into it. 0 (the default) blends the
    /// weights linearly.
    /// </summary>
    public float HeightBlend { get; set; }
}
