using System.Numerics;

namespace Sufficit.Graphics.WebGpu;

/// <summary>Mirror pass for the frame: mirrored view-projection, mirrored eye, water level and its draws.</summary>
internal readonly record struct MirrorPass(bool Enabled, Matrix4x4 ViewProj, Vector3 Eye, float Level, List<uint> Draws)
{
    /// <summary>No mirror this frame.</summary>
    internal static MirrorPass None(List<uint> draws) => new(false, Matrix4x4.Identity, Vector3.Zero, 0, draws);
}
