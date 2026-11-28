namespace Sufficit.Graphics.Physics;

/// <summary>Accumulates frame time into fixed simulation steps, capping catch-up after stalls.</summary>
public struct FixedStepper
{
    private double _remaining;

    /// <summary>Creates a stepper.</summary>
    /// <param name="step">Step in seconds (default 1/120).</param>
    /// <param name="maxSteps">Steps allowed per call; extra time is dropped.</param>
    public FixedStepper(double step = 1d / 120, int maxSteps = 6)
    {
        if (step <= 0) throw new ArgumentOutOfRangeException(nameof(step));
        Step = step;
        MaxSteps = Math.Max(1, maxSteps);
    }

    /// <summary>Step in seconds.</summary>
    public double Step { get; }
    /// <summary>Maximum steps per <see cref="Advance"/>.</summary>
    public int MaxSteps { get; }
    /// <summary>Fraction of a step left over, for interpolating rendered state (0..1).</summary>
    public readonly double Alpha => Step > 0 ? _remaining / Step : 0;

    /// <summary>Adds <paramref name="delta"/> seconds and returns how many steps to run now.</summary>
    public int Advance(double delta)
    {
        _remaining += Math.Clamp(delta, 0, MaxSteps * Step);
        var steps = 0;
        while (_remaining + 1e-10 >= Step && steps < MaxSteps)
        {
            _remaining = Math.Max(0, _remaining - Step);
            steps++;
        }
        return steps;
    }

    /// <summary>Drops accumulated time.</summary>
    public void Reset() => _remaining = 0;
}
