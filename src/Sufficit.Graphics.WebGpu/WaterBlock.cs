using System.Numerics;
using Sufficit.Graphics.Effects;

namespace Sufficit.Graphics.WebGpu;

/// <summary>Packs a <see cref="WaterSurface"/> into the 48-float block read by the water shader.</summary>
internal static class WaterBlock
{
    internal const int Words = 48;

    // 0 mesh id, object index, wave count, mirror (uints) | 4 centre xyz, foam threshold | 8 shallow rgb, clarity
    // 12 deep rgb, reflectivity | 16 + 8i: wave (dir.x, dir.z, k, amplitude), (omega, Q, 0, 0)
    internal static void Write(Span<float> d, WaterSurface water, int mesh, int objectIndex)
    {
        var waves = water.Waves.Take(4).ToArray();
        d[..Words].Clear();
        d[0] = BitConverter.UInt32BitsToSingle((uint)mesh);
        d[1] = BitConverter.UInt32BitsToSingle((uint)objectIndex);
        d[2] = BitConverter.UInt32BitsToSingle((uint)waves.Length);
        d[3] = BitConverter.UInt32BitsToSingle(water.Mirror ? 1u : 0u);
        Set(d, 4, new Vector4(water.Center, water.FoamThreshold));
        Set(d, 8, new Vector4(water.ShallowColor, Math.Max(.05f, water.Clarity)));
        Set(d, 12, new Vector4(water.DeepColor, water.Reflectivity));
        var n = Math.Max(1, waves.Length);
        for (var i = 0; i < waves.Length; i++)
        {
            var w = waves[i];
            var dir = w.Direction.LengthSquared() > 1e-8f ? Vector2.Normalize(w.Direction) : Vector2.UnitX;
            var q = w.Steepness / (w.K * Math.Max(1e-4f, w.Amplitude) * n);
            Set(d, 16 + i * 8, new Vector4(dir.X, dir.Y, w.K, w.Amplitude));
            Set(d, 20 + i * 8, new Vector4(w.Omega, q, 0, 0));
        }
    }

    private static void Set(Span<float> d, int o, Vector4 v) => (d[o], d[o + 1], d[o + 2], d[o + 3]) = (v.X, v.Y, v.Z, v.W);
}
