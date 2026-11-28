using System.Numerics;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics;

/// <summary>Four joint indices of a skinned vertex.</summary>
public readonly record struct JointIndices(ushort J0, ushort J1, ushort J2, ushort J3)
{
    /// <summary>Indexer for 0..3.</summary>
    public ushort this[int i] => i switch { 0 => J0, 1 => J1, 2 => J2, 3 => J3, _ => throw new ArgumentOutOfRangeException(nameof(i)) };
}
