using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// How much of a layered terrain material (<see cref="Material.Terrain"/>, <see cref="TerrainLayers"/>) the renderer shades,
/// decided once at creation (<see cref="WebGpuViewOptions.TerrainQuality"/>, <see cref="MobileQuality.TerrainQuality"/>,
/// reported by <see cref="RenderQuality.TerrainQuality"/>). Each level removes texture samples and arithmetic from the
/// terrain pipelines at compile time; base colours, the splat weights and every layer's colour, roughness and metallic
/// factors are always kept. Measured on a Mali-G72 (C31 in
/// <c>docs/activities/202612011039-sky-crowds-vegetation-terrain.md</c>).
/// </summary>
public enum TerrainQuality
{
    /// <summary>Everything: the layers' normal maps (and the roughness multiplier in their alpha) and height blending.</summary>
    High = 0,
    /// <summary>
    /// No layer normal maps: they are neither uploaded nor sampled, the surface keeps its geometric normal and each layer its
    /// plain <see cref="TerrainLayer.Roughness"/>. Height blending stays. Four texture samples fewer per pixel.
    /// </summary>
    Medium = 1,
    /// <summary><see cref="Medium"/> without height blending: the splat weights mix linearly (<see cref="TerrainLayers.HeightBlend"/> is ignored).</summary>
    Low = 2,
}
