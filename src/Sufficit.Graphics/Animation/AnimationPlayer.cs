namespace Sufficit.Graphics.Animation;

/// <summary>Plays a clip over time with looping, speed and cross-fade.</summary>
public sealed class AnimationPlayer
{
    private AnimationClip? _previous;
    private float _previousTime, _fade, _fadeDuration;

    /// <summary>Current clip.</summary>
    public AnimationClip? Clip { get; private set; }
    /// <summary>Playback time in seconds.</summary>
    public float Time { get; set; }
    /// <summary>Playback rate; negative plays backwards.</summary>
    public float Speed { get; set; } = 1;
    /// <summary>Wrap at the end instead of holding the last pose.</summary>
    public bool Loop { get; set; } = true;
    /// <summary>Paused players keep their pose.</summary>
    public bool Paused { get; set; }

    /// <summary>Starts <paramref name="clip"/>, cross-fading from the current one over <paramref name="fadeSeconds"/>.</summary>
    public void Play(AnimationClip clip, float fadeSeconds = 0, bool restart = true)
    {
        ArgumentNullException.ThrowIfNull(clip);
        if (ReferenceEquals(clip, Clip) && !restart) return;
        if (Clip is not null && fadeSeconds > 0)
        {
            (_previous, _previousTime) = (Clip, Time);
            (_fade, _fadeDuration) = (0, fadeSeconds);
        }
        else _previous = null;
        Clip = clip;
        if (restart) Time = 0;
    }

    /// <summary>Advances by <paramref name="deltaSeconds"/> and writes the blended pose into the nodes.</summary>
    public void Update(float deltaSeconds)
    {
        if (Clip is null) return;
        if (!Paused)
        {
            Time = Advance(Clip, Time, deltaSeconds * Speed);
            if (_previous is not null)
            {
                _previousTime = Advance(_previous, _previousTime, deltaSeconds * Speed);
                _fade += deltaSeconds;
            }
        }
        if (_previous is not null && _fade < _fadeDuration)
        {
            _previous.Apply(_previousTime);
            Clip.Apply(Time, _fade / _fadeDuration);
        }
        else
        {
            _previous = null;
            Clip.Apply(Time);
        }
    }

    private float Advance(AnimationClip clip, float time, float delta)
    {
        var duration = clip.Duration;
        var next = time + delta;
        if (duration <= 0) return 0;
        if (Loop) { next %= duration; if (next < 0) next += duration; return next; }
        return Math.Clamp(next, 0, duration);
    }
}
