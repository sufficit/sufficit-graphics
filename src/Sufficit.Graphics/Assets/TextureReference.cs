using System.Numerics;

namespace Sufficit.Graphics.Assets;

/// <summary>Use of a texture by a material slot.</summary>
public sealed class TextureReference
{
    /// <summary>Referenced texture.</summary>
    public required Texture Texture { get; set; }
    /// <summary>UV set index.</summary>
    public int TexCoord { get; set; }
    /// <summary>Normal map scale or occlusion strength, depending on the slot.</summary>
    public float Scale { get; set; } = 1;
    /// <summary>Optional UV transform.</summary>
    public TextureTransform? Transform { get; set; }
}
