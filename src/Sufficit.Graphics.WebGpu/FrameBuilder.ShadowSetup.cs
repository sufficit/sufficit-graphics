using System.Numerics;

namespace Sufficit.Graphics.WebGpu;

internal sealed partial class FrameBuilder
{
    /// <summary>
    /// Shadow light for the frame: index into the light array and one projection per cascade with its far split
    /// (distance from the camera), texel size in metres (scales the normal offset) and blend band before the split (m).
    /// </summary>
    private readonly record struct ShadowSetup(bool Enabled, int LightIndex, Matrix4x4[] Matrices, float[] Splits, float[] TexelWorld,
        float[] Bands, bool Perspective = false)
    {
        internal static ShadowSetup Disabled(int index) => new(false, index, [], [], [], []);
    }
}
