using System.Numerics;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Cube shadow of one point light: its index in the local light array, the node that carries it (its fixture does not
/// cast) and one perspective projection per face, in the order +X, -X, +Y, -Y, +Z, -Z. Instances are pooled and
/// refilled every frame.
/// </summary>
internal sealed class PointShadow
{
    internal int LightIndex { get; set; }
    internal Node Node { get; set; } = null!;
    internal Matrix4x4[] Faces { get; } = new Matrix4x4[6];
}
