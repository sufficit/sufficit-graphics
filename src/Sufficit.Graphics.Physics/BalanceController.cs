using System.Numerics;

namespace Sufficit.Graphics.Physics;

/// <summary>
/// Linear inverted pendulum balance: gravity amplifies lean, profile-driven muscle feedback opposes it and the
/// extrapolated centre of mass (capture point, Hof 2005) is compared with the base of support to decide
/// between sway, stumble and fall.
/// </summary>
public sealed class BalanceController
{
    private FixedStepper _stepper;
    private Vector2 _lean, _previousLean, _angularVelocity;
    private double _clock, _overreach;
    private readonly double _phase;

    /// <summary>Creates a controller.</summary>
    /// <param name="gravity">Gravity in m/s².</param>
    /// <param name="seed">Varies the disturbance phase between characters.</param>
    /// <param name="step">Fixed simulation step in seconds.</param>
    public BalanceController(double gravity = Physics.Gravity.Default, int seed = 0, double step = 1d / 120)
    {
        Gravity = gravity;
        _phase = seed * 0.618033988749;
        _stepper = new FixedStepper(step);
    }

    /// <summary>Gravity in m/s².</summary>
    public double Gravity { get; set; }
    /// <summary>Active control profile; change it from game events.</summary>
    public BalanceProfile Profile { get; set; } = BalanceProfile.Normal;
    /// <summary>Last state.</summary>
    public BalanceState State { get; private set; }
    /// <summary>Last capture point on the ground.</summary>
    public Vector2 CapturePoint { get; private set; }
    /// <summary>Last signed margin of the capture point to the support (positive inside).</summary>
    public double Margin { get; private set; }
    /// <summary>Heading of the fall on the ground plane, radians from +Z towards +X.</summary>
    public double FallHeading { get; private set; }
    /// <summary>Lean angles (X roll, Y pitch) interpolated for rendering.</summary>
    public Vector2 Lean => Vector2.Lerp(_previousLean, _lean, (float)_stepper.Alpha);
    /// <summary>Lean angular velocity in rad/s.</summary>
    public Vector2 AngularVelocity => _angularVelocity;

    /// <summary>Clears the dynamics and stands the character up.</summary>
    public void Reset()
    {
        _lean = _previousLean = _angularVelocity = CapturePoint = Vector2.Zero;
        _clock = _overreach = Margin = FallHeading = 0;
        _stepper.Reset();
        State = BalanceState.Stable;
    }

    /// <summary>Applies a horizontal impulse in N·s (collisions, punches, wind gusts).</summary>
    public void Impulse(Vector2 impulse, double bodyMass, double centerHeight)
    {
        if (State == BalanceState.Fallen) return;
        var scale = (float)(bodyMass * Math.Max(.1, centerHeight));
        _angularVelocity = Vector2.Clamp(_angularVelocity + impulse / scale, new(-7), new(7));
    }

    /// <summary>Advances the simulation and returns the new state.</summary>
    public BalanceState Advance(in BalanceInput input)
    {
        // Time is not accumulated while the controller is idle, so the interpolated lean stays frozen.
        if (!input.Upright || State == BalanceState.Fallen) return State;
        var steps = _stepper.Advance(input.Delta);
        var profile = Profile;
        var center = input.CenterOfMass;
        var height = Math.Clamp(center.Y, .2f, 2f);
        var omega2 = (float)(Gravity / height);
        var dt = (float)_stepper.Step;
        for (var s = 0; s < steps; s++)
        {
            _previousLean = _lean;
            _clock += _stepper.Step;
            var noise = new Vector2((float)Math.Sin(_clock * 2.7 + _phase), (float)Math.Sin(_clock * 3.9 + .5 + _phase));
            if (input.Supported)
            {
                var torque = -_lean * Math.Max(1.2f, (float)profile.Stiffness - omega2) -
                    _angularVelocity * (float)profile.Damping + noise * (float)profile.Noise;
                _angularVelocity += torque * dt;
            }
            _lean = Vector2.Clamp(_lean + _angularVelocity * dt, new(-.9f), new(.9f));
            CapturePoint = new Vector2(center.X, center.Z) + height * (_lean + _angularVelocity / MathF.Sqrt(omega2));
            if (!input.Supported) { _overreach = 0; continue; }

            Margin = SupportPolygon.CapsuleMargin(CapturePoint, input.LeftFoot, input.RightFoot, input.SoleHalfExtents);
            var reach = profile.StepRecovery + Math.Min(.33, input.Speed * .15);
            var excess = -Margin - reach;
            _overreach = excess > 0 ? _overreach + _stepper.Step : Math.Max(0, _overreach - 2 * _stepper.Step);
            if (_overreach >= profile.FallGrace || _lean.LengthSquared() > .65f)
            {
                var direction = CapturePoint - new Vector2(center.X, center.Z);
                FallHeading = Math.Atan2(direction.X, direction.Y);
                return State = BalanceState.Fallen;
            }
            State = excess > 0 || _lean.LengthSquared() > .13f ? BalanceState.Stumbling
                : _lean.LengthSquared() > .0016f ? BalanceState.Swaying : BalanceState.Stable;
        }
        return State;
    }
}
