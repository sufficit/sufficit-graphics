namespace Sufficit.Graphics.Physics;

/// <summary>
/// Postural control parameters. Games swap or blend profiles from events (alcohol, fatigue, focus, injury).
/// </summary>
/// <param name="Name">Identifier for logs and UI.</param>
/// <param name="Stiffness">Corrective stiffness against lean (1/s²). Must exceed g/h to stay upright unaided.</param>
/// <param name="Damping">Damping of lean velocity (1/s).</param>
/// <param name="Noise">Amplitude of the postural disturbance (rad/s²).</param>
/// <param name="StepRecovery">Distance in metres beyond the support that a recovery step can still catch.</param>
/// <param name="FallGrace">Seconds the capture point may stay unrecoverable before falling.</param>
public sealed record BalanceProfile(string Name, double Stiffness, double Damping, double Noise, double StepRecovery, double FallGrace)
{
    /// <summary>Everyday standing and walking.</summary>
    public static BalanceProfile Normal { get; } = new("normal", 26, 6.2, .20, .22, .20);
    /// <summary>Intoxicated: weak, slow corrections and large sway.</summary>
    public static BalanceProfile Drunk { get; } = new("drunk", 17, 2.7, .85, .10, .15);
    /// <summary>Concentrated: stiff, well damped and quick to recover.</summary>
    public static BalanceProfile Focused { get; } = new("focused", 35, 9.0, .09, .29, .25);
    /// <summary>Tired: softer control and slower reactions than normal.</summary>
    public static BalanceProfile Fatigued { get; } = new("fatigued", 21, 4.4, .35, .16, .18);

    /// <summary>Linear blend between two profiles, e.g. intoxication level 0..1 from Normal to Drunk.</summary>
    public static BalanceProfile Lerp(BalanceProfile from, BalanceProfile to, double t)
    {
        t = Math.Clamp(t, 0, 1);
        double L(double a, double b) => a + (b - a) * t;
        return new BalanceProfile(t < .5 ? from.Name : to.Name,
            L(from.Stiffness, to.Stiffness), L(from.Damping, to.Damping), L(from.Noise, to.Noise),
            L(from.StepRecovery, to.StepRecovery), L(from.FallGrace, to.FallGrace));
    }
}
