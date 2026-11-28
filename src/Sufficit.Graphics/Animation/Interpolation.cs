using System.Numerics;

namespace Sufficit.Graphics.Animation;

/// <summary>Keyframe interpolation.</summary>
public enum Interpolation
{
    /// <summary>Linear (spherical for rotations).</summary>
    Linear,
    /// <summary>Hold the previous key.</summary>
    Step,
    /// <summary>Hermite spline with in/out tangents per key (glTF CUBICSPLINE).</summary>
    CubicSpline
}
