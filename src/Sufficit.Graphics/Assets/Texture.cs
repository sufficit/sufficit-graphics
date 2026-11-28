using System.Numerics;

namespace Sufficit.Graphics.Assets;

/// <summary>Image plus sampler.</summary>
public sealed class Texture
{
    /// <summary>Optional name.</summary>
    public string? Name { get; set; }
    /// <summary>Encoded image.</summary>
    public required Image Image { get; set; }
    /// <summary>Sampling state.</summary>
    public Sampler Sampler { get; set; } = new();
}
