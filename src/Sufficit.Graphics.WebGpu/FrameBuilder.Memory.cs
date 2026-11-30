namespace Sufficit.Graphics.WebGpu;

internal sealed partial class FrameBuilder
{
    /// <summary>Object slots the executor's object buffer holds (see <see cref="GpuMemoryEstimator"/>).</summary>
    internal int SlotCapacity => _slots.Capacity;

    /// <summary>Transmissive tint layers of the last frame and their size in texels.</summary>
    internal (int Layers, int Size) TintTargets => (_tintLayers, (int)_tintTable[TintSizeWord]);
}
