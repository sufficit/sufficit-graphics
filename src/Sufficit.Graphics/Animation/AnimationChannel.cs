using System.Numerics;

namespace Sufficit.Graphics.Animation;

/// <summary>Binds a sampler to a node property.</summary>
public sealed class AnimationChannel
{
    /// <summary>Target node.</summary>
    public required Node Target { get; set; }
    /// <summary>Target property.</summary>
    public AnimationPath Path { get; set; }
    /// <summary>Keyframes.</summary>
    public required AnimationSampler Sampler { get; set; }
}
