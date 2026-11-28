using System.Numerics;

namespace Sufficit.Graphics.Physics;

/// <summary>Quadratic air drag for cloth, hair and accessories driven by a wind field.</summary>
public static class Aerodynamics
{
    /// <summary>Sea-level air density in kg/m³.</summary>
    public const double AirDensity = 1.225;

    /// <summary>
    /// Drag force in newtons on a body moving at <paramref name="bodyVelocity"/> through air moving at
    /// <paramref name="windVelocity"/>: F = ½·ρ·Cd·A·|v|·v with v the relative air velocity.
    /// </summary>
    /// <param name="windVelocity">Air velocity in m/s.</param>
    /// <param name="bodyVelocity">Body velocity in m/s.</param>
    /// <param name="area">Frontal area in m² (a scarf tail is about 0.05).</param>
    /// <param name="dragCoefficient">1.0 to 1.3 for flat cloth, 0.47 for a sphere.</param>
    public static Vector3 Drag(Vector3 windVelocity, Vector3 bodyVelocity, double area, double dragCoefficient = 1.2)
    {
        var relative = windVelocity - bodyVelocity;
        var speed = relative.Length();
        return relative * (float)(.5 * AirDensity * dragCoefficient * area * speed);
    }

    /// <summary>
    /// Horizontal pivot acceleration that makes a <see cref="DampedPendulum"/> lean with the wind: drag divided by
    /// mass, expressed as the opposite pivot acceleration (the inertial frame trick the pendulum already uses).
    /// </summary>
    public static double PendulumWindAcceleration(Vector3 windVelocity, Vector3 swingAxis, double mass, double area, double dragCoefficient = 1.2)
    {
        var force = Drag(windVelocity, Vector3.Zero, area, dragCoefficient);
        return -Vector3.Dot(force, Vector3.Normalize(swingAxis)) / Math.Max(1e-6, mass);
    }
}
