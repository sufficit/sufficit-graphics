using System.Numerics;

namespace Sufficit.Graphics.Animation;

/// <summary>
/// Keyframes: <see cref="Times"/> in seconds and <see cref="Values"/> flattened with
/// <see cref="Components"/> floats per element. Cubic spline keys store in-tangent, value, out-tangent.
/// </summary>
public sealed class AnimationSampler
{
    /// <summary>Increasing key times in seconds.</summary>
    public float[] Times { get; set; } = [];
    /// <summary>Flattened key values.</summary>
    public float[] Values { get; set; } = [];
    /// <summary>Floats per element (3 translation/scale, 4 rotation, N morph weights).</summary>
    public int Components { get; set; } = 3;
    /// <summary>Interpolation.</summary>
    public Interpolation Interpolation { get; set; }

    /// <summary>Last key time.</summary>
    public float Duration => Times.Length == 0 ? 0 : Times[^1];

    /// <summary>Evaluates at <paramref name="time"/> (clamped to the key range) into <paramref name="result"/>.</summary>
    /// <param name="time">Time in seconds.</param>
    /// <param name="result">Destination with <see cref="Components"/> floats.</param>
    /// <param name="quaternion">Normalise and slerp as a quaternion (rotation channels).</param>
    public void Evaluate(float time, Span<float> result, bool quaternion = false)
    {
        var n = Components;
        if (Times.Length == 0) { result[..n].Clear(); return; }
        var stride = Interpolation == Interpolation.CubicSpline ? 3 * n : n;
        var valueOffset = Interpolation == Interpolation.CubicSpline ? n : 0;
        if (time <= Times[0] || Times.Length == 1) { Values.AsSpan(valueOffset, n).CopyTo(result); Normalize(result, n, quaternion); return; }
        if (time >= Times[^1]) { Values.AsSpan((Times.Length - 1) * stride + valueOffset, n).CopyTo(result); Normalize(result, n, quaternion); return; }

        var next = Array.BinarySearch(Times, time);
        if (next >= 0) { Values.AsSpan(next * stride + valueOffset, n).CopyTo(result); Normalize(result, n, quaternion); return; }
        next = ~next;
        var previous = next - 1;
        var t0 = Times[previous];
        var dt = Times[next] - t0;
        var t = dt > 0 ? (time - t0) / dt : 0;

        switch (Interpolation)
        {
            case Interpolation.Step:
                Values.AsSpan(previous * stride, n).CopyTo(result);
                break;
            case Interpolation.Linear when quaternion && n == 4:
                var a = Read(previous * stride);
                var b = Read(next * stride);
                var q = Quaternion.Slerp(a, b, t);
                (result[0], result[1], result[2], result[3]) = (q.X, q.Y, q.Z, q.W);
                break;
            case Interpolation.Linear:
                for (var i = 0; i < n; i++)
                    result[i] = Values[previous * stride + i] + (Values[next * stride + i] - Values[previous * stride + i]) * t;
                break;
            case Interpolation.CubicSpline:
                var t2 = t * t;
                var t3 = t2 * t;
                var h00 = 2 * t3 - 3 * t2 + 1;
                var h10 = t3 - 2 * t2 + t;
                var h01 = -2 * t3 + 3 * t2;
                var h11 = t3 - t2;
                for (var i = 0; i < n; i++)
                {
                    var p0 = Values[previous * stride + n + i];
                    var m0 = Values[previous * stride + 2 * n + i] * dt;
                    var p1 = Values[next * stride + n + i];
                    var m1 = Values[next * stride + i] * dt;
                    result[i] = h00 * p0 + h10 * m0 + h01 * p1 + h11 * m1;
                }
                break;
        }
        Normalize(result, n, quaternion);
    }

    private Quaternion Read(int offset) => new(Values[offset], Values[offset + 1], Values[offset + 2], Values[offset + 3]);

    private static void Normalize(Span<float> value, int n, bool quaternion)
    {
        if (!quaternion || n != 4) return;
        var q = Quaternion.Normalize(new Quaternion(value[0], value[1], value[2], value[3]));
        (value[0], value[1], value[2], value[3]) = (q.X, q.Y, q.Z, q.W);
    }
}
