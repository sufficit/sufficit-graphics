using System.Numerics;

namespace Sufficit.Graphics.Assets;

public sealed partial class EnvironmentMap
{
    /// <summary>A rectangular softbox of the neutral studio, measured in angles around its centre direction.</summary>
    private readonly struct NeutralPanel
    {
        private readonly Vector3 _forward, _right, _up;
        private readonly float _halfWidth, _halfHeight;

        public NeutralPanel(Vector3 direction, Vector3 upHint, float halfWidth, float halfHeight, float radiance)
        {
            _forward = Vector3.Normalize(direction);
            // The overhead panel looks straight up, so its "up" hint is horizontal; the others use world up.
            _right = Vector3.Normalize(Vector3.Cross(upHint, _forward));
            _up = Vector3.Cross(_forward, _right);
            (_halfWidth, _halfHeight, Radiance) = (halfWidth, halfHeight, radiance);
        }

        public float Radiance { get; }

        /// <summary>0 outside, 1 inside, with a soft edge over 20% of each half-size.</summary>
        public float Coverage(Vector3 d)
        {
            var depth = Vector3.Dot(d, _forward);
            if (depth <= 0) return 0;
            var u = MathF.Abs(MathF.Atan2(Vector3.Dot(d, _right), depth));
            var v = MathF.Abs(MathF.Atan2(Vector3.Dot(d, _up), depth));
            var edge = MathF.Min((_halfWidth - u) / (_halfWidth * .2f), (_halfHeight - v) / (_halfHeight * .2f));
            return SmoothStep(0, 1, edge);
        }
    }
}
