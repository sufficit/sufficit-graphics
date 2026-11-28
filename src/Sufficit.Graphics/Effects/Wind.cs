using System.Numerics;

namespace Sufficit.Graphics.Effects;

/// <summary>
/// Horizontal wind with gusts. <see cref="Velocity"/> is the single source of truth: the WebGPU shader evaluates the
/// same expression for vegetation sway, and physics uses it for drag, so cloth and foliage move together.
/// </summary>
public sealed class Wind
{
    private Vector3 _direction = Vector3.UnitX;

    /// <summary>Direction the wind blows towards (horizontal; normalised on set).</summary>
    public Vector3 Direction
    {
        get => _direction;
        set
        {
            var flat = new Vector3(value.X, 0, value.Z);
            _direction = flat.LengthSquared() > 1e-8f ? Vector3.Normalize(flat) : Vector3.UnitX;
        }
    }

    /// <summary>Mean speed in m/s (Beaufort 4, a moderate breeze, is about 6 m/s).</summary>
    public float Speed { get; set; }

    /// <summary>Gust amplitude as a fraction of <see cref="Speed"/> (0 steady, 1 strong gusts).</summary>
    public float Gustiness { get; set; } = .35f;

    /// <summary>Base gust frequency in Hz.</summary>
    public float GustFrequency { get; set; } = .25f;

    /// <summary>Wind velocity in m/s at <paramref name="position"/> and <paramref name="time"/> seconds.</summary>
    public Vector3 Velocity(Vector3 position, double time) => Direction * (Speed * GustFactor(position, time));

    /// <summary>Gust multiplier: two travelling sine waves along the wind direction.</summary>
    public float GustFactor(Vector3 position, double time)
    {
        var along = Vector3.Dot(position, Direction);
        var phase = 2 * MathF.PI * GustFrequency * (float)(time % 3600);
        return 1 + Gustiness * (.6f * MathF.Sin(phase - along * .15f) + .4f * MathF.Sin(2.3f * phase + 1.7f - along * .31f));
    }
}
