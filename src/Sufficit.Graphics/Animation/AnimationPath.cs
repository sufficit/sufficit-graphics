using System.Numerics;

namespace Sufficit.Graphics.Animation;

/// <summary>Node property driven by a channel.</summary>
public enum AnimationPath
{
    /// <summary><see cref="Node.Translation"/>.</summary>
    Translation,
    /// <summary><see cref="Node.Rotation"/>.</summary>
    Rotation,
    /// <summary><see cref="Node.Scale"/>.</summary>
    Scale,
    /// <summary><see cref="Node.MorphWeights"/>.</summary>
    Weights
}
