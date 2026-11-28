using System.Numerics;

namespace Sufficit.Graphics.Assets;

/// <summary>UV transform (KHR_texture_transform): offset, rotation in radians, scale.</summary>
public readonly record struct TextureTransform(Vector2 Offset, float Rotation, Vector2 Scale)
{
    /// <summary>No transform.</summary>
    public static TextureTransform Identity { get; } = new(Vector2.Zero, 0, Vector2.One);

    /// <summary>Applies the transform to a UV coordinate, following the glTF extension order (scale, rotate, translate).</summary>
    public Vector2 Apply(Vector2 uv)
    {
        var (sin, cos) = MathF.SinCos(Rotation);
        var scaled = uv * Scale;
        return new Vector2(cos * scaled.X + sin * scaled.Y, -sin * scaled.X + cos * scaled.Y) + Offset;
    }
}
