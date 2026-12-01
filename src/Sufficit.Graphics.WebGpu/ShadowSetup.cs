using System.Numerics;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Shadow light for the frame: index into the light array and one projection per cascade with its far split
/// (distance from the camera), texel size in metres (scales the normal offset) and blend band before the split (m).
/// The arrays belong to <see cref="CascadeShadows"/> and are refilled every frame. <see cref="ShadowPasses"/> puts back the
/// projection and texel size a cascade was last drawn with while it is redrawn less often than every frame (C32);
/// <paramref name="Centers"/> and <paramref name="Radii"/> are the bounding spheres of the view slices, which such a
/// projection must still cover.
/// </summary>
internal readonly record struct ShadowSetup(bool Enabled, int LightIndex, Matrix4x4[] Matrices, float[] Splits, float[] TexelWorld,
    float[] Bands, Vector3[] Centers, float[] Radii)
{
    internal static ShadowSetup Disabled(int index) => new(false, index, [], [], [], [], [], []);
}
