using System.Numerics;
using Sufficit.Graphics.Assets;
using Sufficit.Graphics.Geometry;
using Sufficit.Graphics.Physics;

namespace Sufficit.Graphics.Viewer;

/// <summary>
/// Standing figure balanced by <see cref="BalanceController"/> with arms simulated as chains of
/// <see cref="DampedPendulum"/> (upper arm, forearm, hand) using de Leva segment masses.
/// </summary>
public sealed partial class BalanceDemo
{
    private const double Step = 1d / 120;
    private const double BodyMass = 75, CenterHeight = .98;
    private static readonly SegmentMassTable Masses = SegmentMassTable.DeLeva;
    private static readonly float[] Lengths = [.30f, .27f, .10f];

    private readonly BalanceController _balance = new(seed: 7);
    private readonly Node _figure;
    private readonly Arm[] _arms;
    private FixedStepper _stepper = new(Step);
    private Vector2 _previousVelocity;
    private double _fallAngle, _fallVelocity, _downTime;

    public BalanceDemo()
    {
        Scene = new Scene { Name = "balance-demo" };
        Material Paint(string name, Vector3 color, float roughness = .6f) =>
            new() { Name = name, BaseColorFactor = new Vector4(color, 1), MetallicFactor = 0, RoughnessFactor = roughness };
        var skin = Paint("skin", new(.85f, .62f, .48f));
        var shirt = Paint("shirt", new(.18f, .42f, .78f));
        var pants = Paint("pants", new(.16f, .17f, .2f));
        var boots = Paint("boots", new(.32f, .2f, .12f), .8f);

        _figure = Scene.Add(new Node("figure"));
        foreach (var side in new[] { -1, 1 })
        {
            Scene.Add(new Node(side < 0 ? "left-foot" : "right-foot") { Translation = new(side * .1f, .04f, .05f), Mesh = MeshBuilder.ToMesh("foot", MeshBuilder.Box(new(.1f, .08f, .26f), boots)) });
            _figure.AddChild(new Node("leg") { Translation = new(side * .1f, .06f, 0), Mesh = MeshBuilder.ToMesh("leg", MeshBuilder.Capsule(.065f, .86f, material: pants)) });
        }
        _figure.AddChild(new Node("torso") { Translation = new(0, .86f, 0), Mesh = MeshBuilder.ToMesh("torso", MeshBuilder.Capsule(.17f, .62f, material: shirt)) });
        _figure.AddChild(new Node("head") { Translation = new(0, 1.66f, 0), Mesh = MeshBuilder.ToMesh("head", MeshBuilder.Sphere(.11f, material: skin)) });

        _arms = new Arm[2];
        for (var a = 0; a < 2; a++)
        {
            var side = a == 0 ? -1 : 1;
            var parent = _figure.AddChild(new Node(a == 0 ? "left-shoulder" : "right-shoulder") { Translation = new(side * .23f, 1.42f, 0) });
            var joints = new Node[3];
            for (var s = 0; s < 3; s++)
            {
                var joint = parent.AddChild(new Node(s switch { 0 => "upper-arm", 1 => "forearm", _ => "hand" }) { Translation = s == 0 ? Vector3.Zero : new(0, -Lengths[s - 1], 0) });
                // Capsules grow along +Y; turn them so the segment hangs below its pivot.
                joint.AddChild(new Node("segment")
                {
                    Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI),
                    Mesh = MeshBuilder.ToMesh("segment", MeshBuilder.Capsule(s == 2 ? .04f : .05f, Lengths[s], material: s == 0 ? shirt : skin))
                });
                joints[s] = joint;
                parent = joint;
            }
            _arms[a] = new Arm(joints);
        }
    }

    public Scene Scene { get; }
    public BalanceState State => _balance.State;
    public BalanceProfile Profile { get => _balance.Profile; set => _balance.Profile = value; }
    public double Margin => _balance.Margin;
    public Vector2 Lean => _balance.Lean;

    public void Push(float impulse, float heading)
    {
        if (_balance.State == BalanceState.Fallen) return;
        _balance.Impulse(new Vector2(MathF.Sin(heading), MathF.Cos(heading)) * impulse, BodyMass, CenterHeight);
    }

    public void StandUp()
    {
        _balance.Reset();
        _fallAngle = _fallVelocity = _downTime = 0;
        _previousVelocity = Vector2.Zero;
    }

    public void Update(double delta)
    {
        var steps = _stepper.Advance(delta);
        for (var i = 0; i < steps; i++) Tick();
    }

    private void Tick()
    {
        var input = new BalanceInput(new Vector3(0, (float)CenterHeight, 0), new(-.1f, .05f), new(.1f, .05f), new(.05f, .13f), 0, Step);
        var state = _balance.Advance(input);
        Quaternion lean;
        Vector2 velocity;
        if (state == BalanceState.Fallen)
        {
            // Rigid inverted pendulum about the feet until the body reaches the ground.
            if (_fallAngle == 0) _fallAngle = Math.Max(.05, _balance.Lean.Length());
            _fallVelocity += Gravity.Default / CenterHeight * Math.Sin(_fallAngle) * Step;
            _fallAngle = Math.Min(1.45, _fallAngle + _fallVelocity * Step);
            if (_fallAngle >= 1.45) { _fallVelocity = 0; _downTime += Step; }
            var heading = _balance.FallHeading;
            var axis = new Vector3((float)Math.Cos(heading), 0, (float)-Math.Sin(heading));
            lean = Quaternion.CreateFromAxisAngle(axis, (float)_fallAngle);
            velocity = Vector2.Zero;
            if (_downTime > 2.5) StandUp();
        }
        else
        {
            var l = _balance.Lean;
            lean = Quaternion.CreateFromYawPitchRoll(0, l.Y, -l.X);
            velocity = _balance.AngularVelocity;
        }
        _figure.Rotation = lean;

        // Shoulder acceleration from the torso's angular acceleration (lever ≈ shoulder height).
        var accel = (velocity - _previousVelocity) / (float)Step * 1.42f;
        _previousVelocity = velocity;
        var torsoPitch = Math.Asin(Math.Clamp(Vector3.Transform(Vector3.UnitY, lean).Z, -1, 1));
        var torsoRoll = Math.Asin(Math.Clamp(-Vector3.Transform(Vector3.UnitY, lean).X, -1, 1));
        foreach (var arm in _arms) arm.Step(torsoPitch, torsoRoll, accel);
    }


    private const double DemoStep = Step;
}
