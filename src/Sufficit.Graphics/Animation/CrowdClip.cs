namespace Sufficit.Graphics.Animation;

/// <summary>An animation clip of a <see cref="SkinnedCrowd"/>, its channels looked up per joint once.</summary>
internal sealed class CrowdClip
{
    internal CrowdClip(AnimationClip clip, Dictionary<Node, int> joints)
    {
        var count = joints.Count;
        (Translation, Rotation, Scale) = (new AnimationSampler?[count], new AnimationSampler?[count], new AnimationSampler?[count]);
        foreach (var channel in clip.Channels)
        {
            if (!joints.TryGetValue(channel.Target, out var joint)) continue;
            switch (channel.Path)
            {
                case AnimationPath.Translation: Translation[joint] = channel.Sampler; break;
                case AnimationPath.Rotation: Rotation[joint] = channel.Sampler; break;
                case AnimationPath.Scale: Scale[joint] = channel.Sampler; break;
            }
        }
        Duration = clip.Duration;
    }

    /// <summary>Samplers per joint index (null: the joint keeps its rest value).</summary>
    internal AnimationSampler?[] Translation { get; }
    internal AnimationSampler?[] Rotation { get; }
    internal AnimationSampler?[] Scale { get; }

    /// <summary>Longest channel in seconds.</summary>
    internal float Duration { get; }
}
