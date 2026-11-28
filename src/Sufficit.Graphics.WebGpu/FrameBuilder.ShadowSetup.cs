using System.Numerics;

namespace Sufficit.Graphics.WebGpu;

internal sealed partial class FrameBuilder
{
    /// <summary>Shadow light chosen for the frame: index into the light array, projection and its radius.</summary>
    private readonly record struct ShadowSetup(bool Enabled, int LightIndex, Matrix4x4 Matrix, float Radius, bool Perspective = false);
}
