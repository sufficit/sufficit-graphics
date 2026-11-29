namespace Sufficit.Graphics.WebGpu;

internal static partial class MaterialBlock
{
    /// <summary>Per-thread buffers for <see cref="AssignUnits"/>, so material packing allocates nothing per frame.</summary>
    internal sealed class Scratch
    {
        [ThreadStatic] private static Scratch? _current;

        internal int[] SlotUnit { get; } = new int[SlotCount];
        internal int[] UnitSlot { get; } = new int[UnitCount];
        internal int[] UnitNeed { get; } = new int[UnitCount];

        internal static Scratch Get() => _current ??= new Scratch();
    }
}
