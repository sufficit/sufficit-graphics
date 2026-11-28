using System.Numerics;

namespace Sufficit.Graphics.WebGpu;

internal sealed partial class FrameBuilder
{
    /// <summary>Mirror pass for the frame: mirrored view-projection, mirrored eye, water level and its draws.</summary>
    private sealed record Reflection(bool Enabled, Matrix4x4 ViewProj, Vector3 Eye, float Level, List<uint> Draws)
    {
        internal static Reflection None { get; } = new(false, Matrix4x4.Identity, Vector3.Zero, 0, []);
    }
}
