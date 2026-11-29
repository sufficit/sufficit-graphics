// Ported from Draco (https://github.com/google/draco), Copyright The Draco Authors, Apache-2.0. See NOTICE.
using System.Numerics;

namespace Sufficit.Graphics.Formats.Gltf.Draco;

/// <summary>Octahedral normal coordinates (Draco <c>OctahedronToolBox</c>, decoding subset).</summary>
internal sealed class OctahedronToolBox
{
    public OctahedronToolBox(int bits)
    {
        if (bits is < 2 or > 30) throw new DracoException($"Invalid octahedral quantization bits {bits}.");
        QuantizationBits = bits;
        MaxQuantizedValue = (1 << bits) - 1;
        MaxValue = MaxQuantizedValue - 1;
        DequantizationScale = 2f / MaxValue;
        CenterValue = MaxValue / 2;
    }

    public int QuantizationBits { get; }
    public int MaxQuantizedValue { get; }
    public int MaxValue { get; }
    public int CenterValue { get; }
    private float DequantizationScale { get; }

    public Vector3 ToUnitVector(int s, int t)
    {
        var y = s * DequantizationScale - 1f;
        var z = t * DequantizationScale - 1f;
        var x = 1f - MathF.Abs(y) - MathF.Abs(z);
        var offset = MathF.Max(-x, 0);
        y += y < 0 ? offset : -offset;
        z += z < 0 ? offset : -offset;
        var squared = x * x + y * y + z * z;
        if (squared < 1e-6f) return Vector3.Zero;
        var d = 1f / MathF.Sqrt(squared);
        return new Vector3(x * d, y * d, z * d);
    }

    public bool IsInDiamond(int s, int t) => (uint)Math.Abs(s) + (uint)Math.Abs(t) <= (uint)CenterValue;

    public void InvertDiamond(ref int s, ref int t)
    {
        int signS, signT;
        if (s >= 0 && t >= 0) (signS, signT) = (1, 1);
        else if (s <= 0 && t <= 0) (signS, signT) = (-1, -1);
        else (signS, signT) = (s > 0 ? 1 : -1, t > 0 ? 1 : -1);
        var cornerS = (uint)(signS * CenterValue);
        var cornerT = (uint)(signT * CenterValue);
        var us = (uint)s;
        var ut = (uint)t;
        us = us + us - cornerS;
        ut = ut + ut - cornerT;
        if (signS * signT >= 0) (us, ut) = (0u - ut, 0u - us);
        else (us, ut) = (ut, us);
        us += cornerS;
        ut += cornerT;
        s = (int)us / 2;
        t = (int)ut / 2;
    }

    public int ModMax(int x) => x > CenterValue ? x - MaxQuantizedValue : x < -CenterValue ? x + MaxQuantizedValue : x;

    /// <summary>Scales an integer vector to an L1 norm of <see cref="CenterValue"/>.</summary>
    public void CanonicalizeIntegerVector(Span<int> v)
    {
        var sum = (long)Math.Abs(v[0]) + Math.Abs(v[1]) + Math.Abs(v[2]);
        if (sum == 0)
        {
            v[0] = CenterValue;
            return;
        }
        v[0] = (int)((long)v[0] * CenterValue / sum);
        v[1] = (int)((long)v[1] * CenterValue / sum);
        var rest = CenterValue - Math.Abs(v[0]) - Math.Abs(v[1]);
        v[2] = v[2] >= 0 ? rest : -rest;
    }

    public void IntegerVectorToQuantizedOctahedralCoords(ReadOnlySpan<int> v, out int s, out int t)
    {
        if (v[0] >= 0)
        {
            s = v[1] + CenterValue;
            t = v[2] + CenterValue;
        }
        else
        {
            s = v[1] < 0 ? Math.Abs(v[2]) : MaxValue - Math.Abs(v[2]);
            t = v[2] < 0 ? Math.Abs(v[1]) : MaxValue - Math.Abs(v[1]);
        }
        Canonicalize(ref s, ref t);
    }

    private void Canonicalize(ref int s, ref int t)
    {
        if (s == 0 && t == 0 || s == 0 && t == MaxValue || s == MaxValue && t == 0) (s, t) = (MaxValue, MaxValue);
        else if (s == 0 && t > CenterValue) t = CenterValue - (t - CenterValue);
        else if (s == MaxValue && t < CenterValue) t = CenterValue + (CenterValue - t);
        else if (t == MaxValue && s < CenterValue) s = CenterValue + (CenterValue - s);
        else if (t == 0 && s > CenterValue) s = CenterValue - (s - CenterValue);
    }
}
