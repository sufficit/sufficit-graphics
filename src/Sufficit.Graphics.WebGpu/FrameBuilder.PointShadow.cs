using System.Numerics;

namespace Sufficit.Graphics.WebGpu;

internal sealed partial class FrameBuilder
{
    /// <summary>
    /// Cube shadow of one point light: its index in the light array, the node that carries it (its fixture does not
    /// cast) and one perspective projection per face, in the order +X, -X, +Y, -Y, +Z, -Z.
    /// </summary>
    private sealed record PointShadow(int LightIndex, Node Node, Vector3 Position, Matrix4x4[] Faces);
}
