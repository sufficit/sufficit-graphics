namespace Sufficit.Graphics.Physics;

/// <summary>Physical parameters of a rod hanging from a pivot.</summary>
/// <param name="Mass">Mass in kg carried by the rod (include distal segments).</param>
/// <param name="Length">Rod length in metres.</param>
/// <param name="CenterRatio">Centre of mass along the rod from the pivot (0..1).</param>
/// <param name="Stiffness">Muscle stiffness towards the target angle (1/s²).</param>
/// <param name="Damping">Viscous damping (1/s).</param>
/// <param name="MinAngle">Lower joint limit in radians.</param>
/// <param name="MaxAngle">Upper joint limit in radians.</param>
public readonly record struct PendulumSegment(
    double Mass, double Length, double CenterRatio = .5, double Stiffness = 40, double Damping = 8,
    double MinAngle = -Math.PI, double MaxAngle = Math.PI);
