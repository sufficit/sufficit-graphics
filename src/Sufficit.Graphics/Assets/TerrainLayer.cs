using System.Numerics;

namespace Sufficit.Graphics.Assets;

/// <summary>One tiling layer of a <see cref="TerrainLayers"/> material.</summary>
public sealed class TerrainLayer
{
    /// <summary>Optional name.</summary>
    public string? Name { get; set; }
    /// <summary>Base colour (sRGB) in RGB, height in alpha (for <see cref="TerrainLayers.HeightBlend"/>); null for white.</summary>
    public TextureReference? BaseColor { get; set; }
    /// <summary>
    /// Tangent-space normal map in RGB (<see cref="TextureReference.Scale"/> is its strength); an alpha channel, when the
    /// image has one, multiplies <see cref="Roughness"/>. Null keeps the surface normal.
    /// </summary>
    public TextureReference? Normal { get; set; }
    /// <summary>Linear colour multiplied with the base colour map.</summary>
    public Vector3 Color { get; set; } = Vector3.One;
    /// <summary>Perceptual roughness, 0..1.</summary>
    public float Roughness { get; set; } = .9f;
    /// <summary>Metalness, 0..1.</summary>
    public float Metallic { get; set; }
    /// <summary>Repeats of the layer's textures across <c>TEXCOORD_0</c> (0 to 1 over a chunk: tiles per chunk).</summary>
    public Vector2 Scale { get; set; } = Vector2.One;
    /// <summary>Multiplier of the height read from the base colour alpha.</summary>
    public float HeightScale { get; set; } = 1;
    /// <summary>Added to the layer's height (raise a layer to make it win the height blend).</summary>
    public float HeightOffset { get; set; }
    /// <summary>
    /// Multiplies the blend of the other layers by this layer's colour (map times <see cref="Color"/>, which may exceed 1)
    /// instead of covering it: surface grain that keeps the colour of the ground below. Its splat channel is the strength
    /// (0 to 1) and takes no part in the normalisation; its normal map, roughness, metalness and height are not used.
    /// </summary>
    public bool Detail { get; set; }
}
