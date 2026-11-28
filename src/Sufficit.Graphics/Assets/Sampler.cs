using System.Numerics;

namespace Sufficit.Graphics.Assets;

/// <summary>Sampling state.</summary>
public sealed class Sampler
{
    /// <summary>Magnification filter.</summary>
    public TextureFilter MagFilter { get; set; }
    /// <summary>Minification filter.</summary>
    public TextureFilter MinFilter { get; set; }
    /// <summary>U wrapping.</summary>
    public TextureWrap WrapS { get; set; } = TextureWrap.Repeat;
    /// <summary>V wrapping.</summary>
    public TextureWrap WrapT { get; set; } = TextureWrap.Repeat;
}
