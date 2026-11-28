using System.Numerics;

namespace Sufficit.Graphics.Assets;

/// <summary>Texture coordinate wrapping, numbered like WebGL/glTF.</summary>
public enum TextureWrap
{
    /// <summary>Repeat.</summary>
    Repeat = 10497,
    /// <summary>Clamp to edge.</summary>
    ClampToEdge = 33071,
    /// <summary>Mirrored repeat.</summary>
    MirroredRepeat = 33648
}
