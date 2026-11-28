using System.Numerics;

namespace Sufficit.Graphics.Assets;

/// <summary>How the alpha channel of the base colour is interpreted.</summary>
public enum AlphaMode
{
    /// <summary>Fully opaque.</summary>
    Opaque,
    /// <summary>Alpha test against <see cref="Material.AlphaCutoff"/>.</summary>
    Mask,
    /// <summary>Alpha blending.</summary>
    Blend
}
