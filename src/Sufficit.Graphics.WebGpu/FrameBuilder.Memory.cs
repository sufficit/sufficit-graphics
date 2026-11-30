namespace Sufficit.Graphics.WebGpu;

internal sealed partial class FrameBuilder
{
    /// <summary>Object slots the executor's object buffer holds (see <see cref="GpuMemoryEstimator"/>).</summary>
    internal int SlotCapacity => _slots.Capacity;

    /// <summary>Ask the executor to time every render pass (header word 38); it does so only when its device has timestamp queries.</summary>
    internal bool GpuTiming { get; set; }
}
