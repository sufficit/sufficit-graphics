using Sufficit.Graphics.Physics;

namespace Sufficit.Graphics.Tests;

public class PhysicsTests
{
    [Fact]
    public void DeLevaTableSumsToOne()
    {
        var table = SegmentMassTable.DeLeva;
        var total = Enum.GetValues<BodySegment>().Sum(s => table[s].Fraction * (SegmentMassTable.IsLimb(s) ? 2 : 1));
        Assert.Equal(1, total, 3);
        Assert.Equal(5.6, table.Mass(BodySegment.Head, 80), 6);
        Assert.Throws<ArgumentException>(() => new SegmentMassTable(new Dictionary<BodySegment, SegmentMass> { [BodySegment.Head] = new(.5, .5) }));
    }

    [Fact]
    public void CenterOfMassWeightsSegments()
    {
        var com = new CenterOfMass();
        com.Add(Vector3.Zero, new Vector3(0, 2, 0), new SegmentMass(.5, .5));
        com.Add(new Vector3(2, 0, 0), .5);
        Assert.Equal(new Vector3(1, .5f, 0), com.Value);
        Assert.Equal(1, com.Mass, 6);
    }

    [Fact]
    public void FreePendulumMatchesTheAnalyticPeriod()
    {
        var segment = new PendulumSegment(Mass: 2, Length: .6, CenterRatio: .5, Stiffness: 0, Damping: 0);
        var pendulum = new DampedPendulum { Angle = .05 };
        const double dt = 1d / 2000;
        double time = 0, previous = pendulum.Angle, firstCrossing = -1, secondCrossing = -1;
        while (time < 5 && secondCrossing < 0)
        {
            pendulum.Step(segment, 0, dt);
            time += dt;
            if (previous > 0 && pendulum.Angle <= 0) { if (firstCrossing < 0) firstCrossing = time; else secondCrossing = time; }
            previous = pendulum.Angle;
        }
        var expected = DampedPendulum.NaturalPeriod(segment); // 2π·sqrt(2L/3g) for a uniform rod
        Assert.Equal(2 * Math.PI * Math.Sqrt(2 * .6 / (3 * Gravity.Default)), expected, 6);
        Assert.Equal(expected, secondCrossing - firstCrossing, 2);
    }

    [Fact]
    public void PendulumRespectsJointLimits()
    {
        var segment = new PendulumSegment(1, .3, MinAngle: -.2, MaxAngle: .2, Stiffness: 400, Damping: 1);
        var pendulum = new DampedPendulum();
        for (var i = 0; i < 600; i++) pendulum.Step(segment, 1, 1d / 120);
        Assert.Equal(.2, pendulum.Angle, 6);
    }

    [Fact]
    public void ConvexMarginIsSignedDistance()
    {
        Vector2[] square = [new(-1, -1), new(1, -1), new(1, 1), new(-1, 1)];
        Assert.Equal(1, SupportPolygon.ConvexMargin(Vector2.Zero, square), 5);
        Assert.Equal(-1, SupportPolygon.ConvexMargin(new Vector2(2, 0), square), 5);
        Array.Reverse(square);
        Assert.Equal(.5, SupportPolygon.ConvexMargin(new Vector2(.5f, 0), square), 5);
        Assert.True(SupportPolygon.CapsuleMargin(new Vector2(0, 0), new(-.1f, 0), new(.1f, 0), new(.05f, .12f)) > 0);
    }

    [Fact]
    public void FixedStepperCapsCatchUp()
    {
        var stepper = new FixedStepper(.01, 4);
        Assert.Equal(0, stepper.Advance(.005d));
        Assert.Equal(1, stepper.Advance(.005));
        Assert.Equal(4, stepper.Advance(10));
    }

    private static BalanceState Push(BalanceProfile profile, double impulse)
    {
        var balance = new BalanceController { Profile = profile };
        var input = new BalanceInput(new Vector3(0, .98f, 0), new(-.1f, 0), new(.1f, 0), new(.05f, .13f), Speed: 0, Delta: 1d / 60);
        for (var i = 0; i < 60; i++) balance.Advance(input);
        balance.Impulse(new Vector2((float)impulse, 0), 75, .98);
        var worst = BalanceState.Stable;
        for (var i = 0; i < 240 && balance.State != BalanceState.Fallen; i++)
        {
            var s = balance.Advance(input);
            if (s > worst) worst = s;
        }
        return balance.State == BalanceState.Fallen ? BalanceState.Fallen : worst;
    }

    [Fact]
    public void ProfilesChangeTheOutcomeOfTheSamePush()
    {
        Assert.NotEqual(BalanceState.Fallen, Push(BalanceProfile.Focused, 110));
        Assert.Equal(BalanceState.Fallen, Push(BalanceProfile.Drunk, 110));
        Assert.True(Push(BalanceProfile.Normal, 20) <= BalanceState.Swaying);
    }

    [Fact]
    public void IdleControllerKeepsTheRenderedLean()
    {
        var balance = new BalanceController { Profile = BalanceProfile.Drunk };
        var input = new BalanceInput(new Vector3(0, .95f, 0), new(-.09f, 0), new(.09f, 0), new(.08f, .14f), Speed: 0, Delta: 1d / 120);
        balance.Impulse(new Vector2(300, 0), 70, .95);
        for (var i = 0; i < 360 && balance.State != BalanceState.Fallen; i++) balance.Advance(input);
        Assert.Equal(BalanceState.Fallen, balance.State);
        var fallen = balance.Lean;
        balance.Advance(input with { Delta = 1d / 300 });
        balance.Advance(input with { Delta = 1d / 45 });
        Assert.Equal(fallen, balance.Lean);

        balance.Reset();
        balance.Impulse(new Vector2(20, 0), 70, .95);
        balance.Advance(input with { Delta = 1d / 200 });
        var upright = balance.Lean;
        balance.Advance(input with { Delta = 1d / 70, Upright = false });
        Assert.Equal(upright, balance.Lean);
    }

    [Fact]
    public void ProfilesBlend()
    {
        var half = BalanceProfile.Lerp(BalanceProfile.Normal, BalanceProfile.Drunk, .5);
        Assert.Equal((26 + 17) / 2d, half.Stiffness, 6);
        Assert.Equal(BalanceProfile.Normal, BalanceProfile.Normal with { });
    }
}
