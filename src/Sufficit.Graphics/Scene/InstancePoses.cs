using System.Numerics;
using Sufficit.Graphics.Geometry;

namespace Sufficit.Graphics;

/// <summary>
/// One joint palette per instance of a skinned node (<see cref="NodeInstances.Poses"/>): a crowd of characters that share
/// a mesh and a skin layout but not a pose. Each palette holds <see cref="JointCount"/> joint matrices in the space of the
/// mesh, ready for skinning (<c>inverseBind * jointPose</c> relative to the mesh node, as
/// <see cref="Skin.ComputeJointMatrices"/> gives them), so the skin's joint nodes are not read. Renderers draw every
/// instance that shares the mesh and material in one instanced draw, each with its own palette. Palettes are written in
/// place (<see cref="Palette"/>); <see cref="Animation.SkinnedCrowd"/> fills them from animation clips.
/// </summary>
public sealed class InstancePoses
{
    private readonly Matrix4x4[] _matrices;

    /// <summary>Creates <paramref name="count"/> palettes of <paramref name="jointCount"/> identity matrices (the bind pose).</summary>
    public InstancePoses(int count, int jointCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(jointCount);
        (Count, JointCount) = (count, jointCount);
        _matrices = new Matrix4x4[count * jointCount];
        Array.Fill(_matrices, Matrix4x4.Identity);
    }

    /// <summary>Number of palettes (one per instance).</summary>
    public int Count { get; }

    /// <summary>Joint matrices per palette; equals the skin's joint count.</summary>
    public int JointCount { get; }

    /// <summary>
    /// Bounds in the mesh's space that enclose every pose the palettes can take, padded for the flesh around the bones.
    /// Renderers cull and shadow-fit each instance with it, transformed by the instance; empty means the mesh's own bounds.
    /// </summary>
    public BoundingBox Bounds { get; set; } = BoundingBox.Empty;

    /// <summary>The joint matrices of instance <paramref name="instance"/>, to read or write in place.</summary>
    public Span<Matrix4x4> Palette(int instance)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(instance);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(instance, Count);
        return _matrices.AsSpan(instance * JointCount, JointCount);
    }

    /// <summary>Every palette, instance after instance (<see cref="JointCount"/> matrices each): what renderers upload.</summary>
    public ReadOnlySpan<Matrix4x4> Matrices => _matrices;
}
