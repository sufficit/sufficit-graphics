using System.Runtime.CompilerServices;

namespace Sufficit.Graphics.WebGpu;

/// <summary>Identity of a slot owner (and the instance of a node's mesh, -1 for none), compared by reference so looking a slot up never boxes or calls user code.</summary>
internal readonly struct ObjectSlotKey(object owner, object? part, int instance) : IEquatable<ObjectSlotKey>
{
    private readonly object _owner = owner;
    private readonly object? _part = part;
    private readonly int _instance = instance;

    public bool Equals(ObjectSlotKey other) => ReferenceEquals(_owner, other._owner) && ReferenceEquals(_part, other._part) && _instance == other._instance;

    public override bool Equals(object? obj) => obj is ObjectSlotKey other && Equals(other);

    public override int GetHashCode() =>
        (RuntimeHelpers.GetHashCode(_owner) * 397 ^ (_part is null ? 0 : RuntimeHelpers.GetHashCode(_part))) * 31 + _instance;
}
