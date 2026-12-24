namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// The kinds of GPU passes a frame encodes, as C# names them for timing (<see cref="PassTiming"/>) and debug labels. The
/// executors look the values up by name (<c>options.passKinds</c>), so the numbers are decided here only. Values are
/// stable; new kinds are only appended.
/// </summary>
public enum RenderPassKind
{
    /// <summary>One depth pass per directional-light shadow cascade.</summary>
    CascadeShadow = 0,
    /// <summary>One depth pass per shadowed spot light.</summary>
    SpotShadow = 1,
    /// <summary>One depth pass per face of each shadowed point light.</summary>
    PointShadow = 2,
    /// <summary>Transmissive casters multiplied into the coloured shadow layers.</summary>
    TransmissiveShadow = 3,
    /// <summary>The planar mirror under water surfaces.</summary>
    Reflection = 4,
    /// <summary>The main pass: opaque draws (and every draw when nothing refracts).</summary>
    Opaque = 5,
    /// <summary>The mip chain of the opaque scene copy that water and transmissive materials refract.</summary>
    SceneCopy = 6,
    /// <summary>The pass after the opaque copy: water, blended and transmissive draws, rain.</summary>
    Transparent = 7,
    /// <summary>Bloom down- and up-sampling.</summary>
    Bloom = 8,
    /// <summary>The output pass: fog, ambient occlusion (upsampled), bloom composite, tone mapping, debug views.</summary>
    Output = 9,
    /// <summary>Screen-space ambient occlusion from the depth buffer, at full or reduced resolution (<see cref="AmbientOcclusionQuality"/>).</summary>
    AmbientOcclusion = 10,
    /// <summary>The compute pass that culls large instance sets on the GPU and writes their indirect draw arguments (C29).</summary>
    Culling = 11,
    /// <summary>Volumetric fog at a reduced resolution (<see cref="WebGpuViewOptions.FogScale"/>); at full resolution it runs in the output pass.</summary>
    Fog = 12,
}
