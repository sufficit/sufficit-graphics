namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// The kind of GPU a renderer runs on, which picks its quality defaults (<see cref="WebGpuViewOptions.DeviceClass"/>,
/// <see cref="RenderQuality"/>).
/// </summary>
public enum DeviceClass
{
    /// <summary>Decided from the adapter: <see cref="Mobile"/> for ARM Mali, Qualcomm Adreno and Imagination PowerVR GPUs, <see cref="Desktop"/> otherwise.</summary>
    Automatic = 0,
    /// <summary>Discrete and integrated desktop or laptop GPUs: the options as they are.</summary>
    Desktop = 1,
    /// <summary>Mobile, tile-based GPUs: <see cref="WebGpuViewOptions.Mobile"/> replaces the cost-related options.</summary>
    Mobile = 2,
}
