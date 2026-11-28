using System.Numerics;

namespace Sufficit.Graphics.Assets;

/// <summary>Magnification and minification filters, numbered like WebGL/glTF.</summary>
public enum TextureFilter
{
    /// <summary>Backend default.</summary>
    Default = 0,
    /// <summary>GL_NEAREST.</summary>
    Nearest = 9728,
    /// <summary>GL_LINEAR.</summary>
    Linear = 9729,
    /// <summary>GL_NEAREST_MIPMAP_NEAREST.</summary>
    NearestMipmapNearest = 9984,
    /// <summary>GL_LINEAR_MIPMAP_NEAREST.</summary>
    LinearMipmapNearest = 9985,
    /// <summary>GL_NEAREST_MIPMAP_LINEAR.</summary>
    NearestMipmapLinear = 9986,
    /// <summary>GL_LINEAR_MIPMAP_LINEAR.</summary>
    LinearMipmapLinear = 9987
}
