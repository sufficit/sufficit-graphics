namespace Sufficit.Graphics.Physics;

/// <summary>
/// One-axis damped, driven pendulum. Angle 0 hangs straight down; gravity pulls back towards it while
/// a spring-damper "muscle" drives towards a target. Chain several to get elbow and wrist lag.
/// </summary>
public struct DampedPendulum
{
    /// <summary>Angle in radians from the hanging direction.</summary>
    public double Angle;
    /// <summary>Angular velocity in rad/s.</summary>
    public double Velocity;

    /// <summary>Advances one step with semi-implicit Euler.</summary>
    /// <param name="segment">Physical parameters.</param>
    /// <param name="target">Driven target angle.</param>
    /// <param name="step">Step in seconds.</param>
    /// <param name="gravity">Gravity in m/s².</param>
    /// <param name="pivotAcceleration">Horizontal pivot acceleration in m/s² (inertial force on the rod).</param>
    public void Step(in PendulumSegment segment, double target, double step, double gravity = Gravity.Default, double pivotAcceleration = 0)
    {
        var length = Math.Max(1e-3, segment.Length);
        var radius = Math.Max(.025 * length, segment.CenterRatio * length);
        var mass = Math.Max(1e-6, segment.Mass);
        // Rod about its end; mass cancels against the gravity torque, but keep it explicit for clarity.
        var inertia = mass * length * length / 3;
        var (sin, cos) = Math.SinCos(Angle);
        var passive = -mass * radius * (gravity * sin + pivotAcceleration * cos) / inertia;
        var acceleration = passive + segment.Stiffness * (target - Angle) - segment.Damping * Velocity;
        Velocity += acceleration * step;
        Angle += Velocity * step;
        if (Angle < segment.MinAngle) { Angle = segment.MinAngle; if (Velocity < 0) Velocity = 0; }
        else if (Angle > segment.MaxAngle) { Angle = segment.MaxAngle; if (Velocity > 0) Velocity = 0; }
    }

    /// <summary>Natural period in seconds of the undamped, undriven pendulum for small angles.</summary>
    public static double NaturalPeriod(in PendulumSegment segment, double gravity = Gravity.Default)
    {
        var length = Math.Max(1e-3, segment.Length);
        var radius = Math.Max(.025 * length, segment.CenterRatio * length);
        return 2 * Math.PI * Math.Sqrt(length * length / 3 / (radius * gravity));
    }
}
