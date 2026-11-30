using System.Numerics;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Shadow of one spot light: its index in the light array, its perspective projection through the cone and the
/// width of a shadow texel per metre of distance from the light (scales the normal offset and the depth bias).
/// </summary>
internal readonly record struct SpotShadow(int LightIndex, Matrix4x4 Matrix, float TexelPerMetre);
