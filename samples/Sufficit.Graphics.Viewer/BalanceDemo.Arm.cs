using System.Numerics;
using Sufficit.Graphics.Physics;

namespace Sufficit.Graphics.Viewer;

public sealed partial class BalanceDemo
{
    private sealed class Arm(Node[] joints)
    {
        private readonly DampedPendulum[] _pitch = new DampedPendulum[3], _roll = new DampedPendulum[3];
        private static readonly BodySegment[] Segments = [BodySegment.UpperArm, BodySegment.Forearm, BodySegment.Hand];

        public void Step(double torsoPitch, double torsoRoll, Vector2 accel)
        {
            double parentPitch = torsoPitch, parentRoll = torsoRoll;
            for (var s = 0; s < 3; s++)
            {
                // Each segment carries its own mass plus everything distal to it.
                var mass = Segments.Skip(s).Sum(x => Masses.Mass(x, BodyMass));
                var segment = new PendulumSegment(mass, Lengths[s], Masses[Segments[s]].CenterRatio,
                    Stiffness: s == 0 ? 6 : 4, Damping: s == 0 ? 3.2 : 2.6, MinAngle: -1.2, MaxAngle: s == 1 ? 1.4 : 1.2);
                // World-space angles: gravity acts on them, muscles pull loosely towards the parent.
                _pitch[s].Step(segment, parentPitch, DemoStep, pivotAcceleration: -accel.Y);
                _roll[s].Step(segment with { MinAngle = -.6, MaxAngle = .6 }, parentRoll, DemoStep, pivotAcceleration: accel.X);
                joints[s].Rotation = Quaternion.CreateFromYawPitchRoll(0, (float)(_pitch[s].Angle - parentPitch), (float)(_roll[s].Angle - parentRoll));
                (parentPitch, parentRoll) = (_pitch[s].Angle, _roll[s].Angle);
            }
        }
    }
}
