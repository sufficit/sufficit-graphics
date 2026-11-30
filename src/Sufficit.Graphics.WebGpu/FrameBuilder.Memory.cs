namespace Sufficit.Graphics.WebGpu;

internal sealed partial class FrameBuilder
{
    /// <summary>Object slots the executor's object buffer holds (see <see cref="GpuMemoryEstimator"/>).</summary>
    internal int SlotCapacity => _slots.Capacity;
}
