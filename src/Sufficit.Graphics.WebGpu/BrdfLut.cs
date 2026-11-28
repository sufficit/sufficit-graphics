using System.Numerics;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Split-sum environment BRDF (Karis 2013): for each (N·V, roughness) the scale A and bias B so that
/// the specular integral is F0·A + B. Generated in C# with GGX importance sampling; the same table drives
/// the multiple-scattering compensation (Fdez-Agüera 2019) in the shader.
/// </summary>
internal static class BrdfLut
{
    /// <summary>Row-major (roughness rows, N·V columns) pairs A, B.</summary>
    internal static float[] Generate(int size = 32, int samples = 256)
    {
        var table = new float[size * size * 2];
        for (var row = 0; row < size; row++)
        {
            var roughness = (row + .5f) / size;
            for (var column = 0; column < size; column++)
            {
                var nv = (column + .5f) / size;
                var (a, b) = Integrate(nv, roughness, samples);
                table[(row * size + column) * 2] = a;
                table[(row * size + column) * 2 + 1] = b;
            }
        }
        return table;
    }

    internal static (float A, float B) Integrate(float nv, float roughness, int samples)
    {
        var v = new Vector3(MathF.Sqrt(1 - nv * nv), 0, nv);
        var alpha = roughness * roughness;
        var k = alpha / 2; // Smith-Schlick k for image-based lighting
        float a = 0, b = 0;
        for (var i = 0; i < samples; i++)
        {
            var (u1, u2) = Hammersley(i, samples);
            // GGX importance sample of the half vector around N = +Z.
            var phi = 2 * MathF.PI * u1;
            var cosTheta = MathF.Sqrt((1 - u2) / (1 + (alpha * alpha - 1) * u2));
            var sinTheta = MathF.Sqrt(1 - cosTheta * cosTheta);
            var h = new Vector3(sinTheta * MathF.Cos(phi), sinTheta * MathF.Sin(phi), cosTheta);
            var l = 2 * Vector3.Dot(v, h) * h - v;
            var nl = Math.Max(l.Z, 0);
            if (nl <= 0) continue;
            var nh = Math.Max(h.Z, 0);
            var vh = Math.Max(Vector3.Dot(v, h), 0);
            var g = nv / (nv * (1 - k) + k) * (nl / (nl * (1 - k) + k));
            var gVis = g * vh / (nh * nv);
            var fc = MathF.Pow(1 - vh, 5);
            a += (1 - fc) * gVis;
            b += fc * gVis;
        }
        return (a / samples, b / samples);
    }

    private static (float, float) Hammersley(int i, int n)
    {
        var bits = (uint)i;
        bits = (bits << 16) | (bits >> 16);
        bits = ((bits & 0x55555555u) << 1) | ((bits & 0xAAAAAAAAu) >> 1);
        bits = ((bits & 0x33333333u) << 2) | ((bits & 0xCCCCCCCCu) >> 2);
        bits = ((bits & 0x0F0F0F0Fu) << 4) | ((bits & 0xF0F0F0F0u) >> 4);
        bits = ((bits & 0x00FF00FFu) << 8) | ((bits & 0xFF00FF00u) >> 8);
        return ((float)i / n, bits * 2.3283064365386963e-10f);
    }

    /// <summary>Packs floats as IEEE half precision (rgba16float/rg16float uploads).</summary>
    internal static byte[] ToHalf(ReadOnlySpan<float> values, int sourceChannels, int targetChannels, float fill = 1)
    {
        var count = values.Length / sourceChannels;
        var result = new byte[count * targetChannels * 2];
        for (var i = 0; i < count; i++)
            for (var c = 0; c < targetChannels; c++)
            {
                var value = c < sourceChannels ? values[i * sourceChannels + c] : fill;
                BitConverter.TryWriteBytes(result.AsSpan((i * targetChannels + c) * 2, 2), BitConverter.HalfToUInt16Bits((Half)Math.Min(value, 65000f)));
            }
        return result;
    }
}
