namespace Sufficit.Graphics.Animation;

/// <summary>
/// How often a <see cref="SkinnedCrowd"/> evaluates each character's pose: every frame up close, then every 2, 4, 8, ...
/// frames past each of <see cref="Distances"/>, and every <see cref="OutOfViewInterval"/> frames while the character is
/// outside the view (its shadow may still show). Characters are staggered, so the poses evaluated per frame stay even.
/// Animation time always advances; a character that skips frames jumps to its current time when it is evaluated.
/// </summary>
public sealed class CrowdLod
{
    /// <summary>Distances from the viewer in metres at which the update interval doubles (ascending). Default 15, 30 and 60.</summary>
    public float[] Distances { get; set; } = [15, 30, 60];

    /// <summary>Frames between pose updates of a character outside the view (default 8; 1 updates it every frame).</summary>
    public int OutOfViewInterval { get; set; } = 8;

    /// <summary>
    /// Frames between pose updates for a character at <paramref name="distance"/>: 1 before the first of
    /// <see cref="Distances"/>, doubling at each one passed; <see cref="OutOfViewInterval"/> when it is not in view.
    /// </summary>
    public int Interval(float distance, bool inView)
    {
        if (!inView) return Math.Max(1, OutOfViewInterval);
        var band = 0;
        var distances = Distances;
        while (band < distances.Length && band < 16 && distance >= distances[band]) band++;
        return 1 << band;
    }

    /// <summary>
    /// True when character <paramref name="character"/> is evaluated in frame <paramref name="frame"/> at an interval of
    /// <paramref name="interval"/> frames: characters are offset by their index, so one in <paramref name="interval"/> of them
    /// is evaluated per frame.
    /// </summary>
    public static bool IsDue(int character, long frame, int interval) => interval <= 1 || (frame + character) % interval == 0;
}
