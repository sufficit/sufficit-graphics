using System.Numerics;

namespace Sufficit.Graphics.Physics;

/// <summary>Inputs for one <see cref="BalanceController.Advance"/> call. Ground coordinates are XZ in metres.</summary>
/// <param name="CenterOfMass">Centre of mass in character space, Y above the support plane.</param>
/// <param name="LeftFoot">Left sole centre on the ground.</param>
/// <param name="RightFoot">Right sole centre on the ground.</param>
/// <param name="SoleHalfExtents">Half width (X) and half length (Y) of one sole.</param>
/// <param name="Speed">Horizontal speed in m/s; walking widens the recoverable region.</param>
/// <param name="Delta">Frame time in seconds.</param>
/// <param name="Supported">At least one foot is on the ground.</param>
/// <param name="Upright">The posture is standing or walking (balance is not simulated otherwise).</param>
public readonly record struct BalanceInput(
    Vector3 CenterOfMass, Vector2 LeftFoot, Vector2 RightFoot, Vector2 SoleHalfExtents,
    double Speed, double Delta, bool Supported = true, bool Upright = true);
