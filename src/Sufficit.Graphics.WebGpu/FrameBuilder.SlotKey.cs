using System.Runtime.CompilerServices;

namespace Sufficit.Graphics.WebGpu;

internal sealed partial class FrameBuilder
{
    /// <summary>Identity of a slot owner (and the instance of a node's mesh, -1 for none), compared by reference so looking a slot up never boxes or calls user code.</summary>
    private readonly struct SlotKey(object owner, object? part, int instance) : IEquatable<SlotKey>
    {
        private readonly object _owner = owner;
        private readonly object? _part = part;
        private readonly int _instance = instance;

        public bool Equals(SlotKey other) => ReferenceEquals(_owner, other._owner) && ReferenceEquals(_part, other._part) && _instance == other._instance;

        public override bool Equals(object? obj) => obj is SlotKey other && Equals(other);

        public override int GetHashCode() =>
            (RuntimeHelpers.GetHashCode(_owner) * 397 ^ (_part is null ? 0 : RuntimeHelpers.GetHashCode(_part))) * 31 + _instance;
    }
}
