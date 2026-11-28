using System.Numerics;

namespace Sufficit.Graphics.Animation;

/// <summary>Named set of channels played together (a glTF animation).</summary>
public sealed class AnimationClip
{
    /// <summary>Optional name.</summary>
    public string? Name { get; set; }
    /// <summary>Channels.</summary>
    public List<AnimationChannel> Channels { get; } = [];

    /// <summary>Longest channel in seconds.</summary>
    public float Duration => Channels.Count == 0 ? 0 : Channels.Max(c => c.Sampler.Duration);

    /// <summary>Writes the pose at <paramref name="time"/> into the target nodes.</summary>
    /// <param name="time">Time in seconds.</param>
    /// <param name="weight">Blend weight towards the sampled pose, 0..1. One replaces the current pose.</param>
    public void Apply(float time, float weight = 1)
    {
        Span<float> buffer = stackalloc float[4];
        Span<float> morph = stackalloc float[64];
        foreach (var channel in Channels)
        {
            var node = channel.Target;
            switch (channel.Path)
            {
                case AnimationPath.Translation:
                    channel.Sampler.Evaluate(time, buffer);
                    node.Translation = Vector3.Lerp(node.Translation, new Vector3(buffer[0], buffer[1], buffer[2]), weight);
                    break;
                case AnimationPath.Scale:
                    channel.Sampler.Evaluate(time, buffer);
                    node.Scale = Vector3.Lerp(node.Scale, new Vector3(buffer[0], buffer[1], buffer[2]), weight);
                    break;
                case AnimationPath.Rotation:
                    channel.Sampler.Evaluate(time, buffer, quaternion: true);
                    var q = new Quaternion(buffer[0], buffer[1], buffer[2], buffer[3]);
                    node.Rotation = weight >= 1 ? q : Quaternion.Normalize(Quaternion.Slerp(node.Rotation, q, weight));
                    break;
                case AnimationPath.Weights:
                    var count = channel.Sampler.Components;
                    var weights = node.MorphWeights is { } w && w.Length == count ? w : node.MorphWeights = new float[count];
                    var sampled = count <= morph.Length ? morph[..count] : new float[count];
                    channel.Sampler.Evaluate(time, sampled);
                    for (var i = 0; i < count; i++) weights[i] += (sampled[i] - weights[i]) * weight;
                    break;
            }
        }
    }
}
