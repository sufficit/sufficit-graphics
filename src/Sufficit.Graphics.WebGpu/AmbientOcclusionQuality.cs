namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// How much the screen-space ambient occlusion pass costs (<see cref="SceneLighting.AmbientOcclusionQuality"/>). The pass
/// reads only the depth buffer; below full resolution the output pass upsamples it with weights that follow depth, so
/// occlusion does not bleed across silhouettes.
/// </summary>
public enum AmbientOcclusionQuality
{
    /// <summary>
    /// Decided by the renderer: <see cref="Medium"/> on mobile GPUs (ARM Mali, Qualcomm Adreno, Imagination PowerVR and
    /// other tile-based adapters), <see cref="High"/> elsewhere.
    /// </summary>
    Automatic = 0,
    /// <summary>Every pixel, 12 samples.</summary>
    High = 1,
    /// <summary>Half resolution (a quarter of the pixels), 12 samples, depth-aware upsampling.</summary>
    Medium = 2,
    /// <summary>Half resolution, 6 samples, depth-aware upsampling.</summary>
    Low = 3,
}
