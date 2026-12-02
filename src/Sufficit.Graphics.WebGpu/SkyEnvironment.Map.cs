using System.Numerics;
using System.Runtime.InteropServices;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.WebGpu;

internal sealed partial class SkyEnvironment
{
    // A map row is written in runs of this many texels, and each row of the half-resolution SH9 projection too, so one unit
    // stays within a fraction of the frame budget on interpreted WebAssembly (a whole 256-texel row took about 3 ms there).
    internal const int RunTexels = 32;

    // Units of the map: per map row its runs, and after every odd row the runs of one half-resolution SH9 row.
    private int RowUnits => _detail.MapWidth / RunTexels;
    private int ShUnits => Math.Max(1, _detail.MapWidth / 2 / RunTexels);
    private int MapUnits => _detail.MapHeight / 2 * (2 * RowUnits + ShUnits);

    private void MapUnit(Slot slot, int unit)
    {
        var pair = 2 * RowUnits + ShUnits;
        var (y2, k) = (unit / pair, unit % pair);
        if (k < 2 * RowUnits)
        {
            var (y, run) = (2 * y2 + k / RowUnits, k % RowUnits);
            MapRun(slot, y, run * RunTexels, (run + 1) * RunTexels);
        }
        else
        {
            var w = _detail.MapWidth / 2;
            var run = k - 2 * RowUnits;
            AccumulateIrradiance(slot.Rgb, y2, run * w / ShUnits, (run + 1) * w / ShUnits);
        }
    }

    private void MapRun(Slot slot, int y, int from, int to)
    {
        var (rgb, width) = (slot.Rgb, _detail.MapWidth);
        var half = MemoryMarshal.Cast<byte, ushort>(slot.Half.AsSpan());
        var (sinTheta, cosTheta) = MathF.SinCos((y + .5f) / _detail.MapHeight * MathF.PI);
        var (y0, y1, fy) = SkyView.Cell(_sunView.RowOf(cosTheta), _sunView.Rows);
        var (row0, row1) = (y0 * _sunView.Columns, y1 * _sunView.Columns);
        var ground = cosTheta < 0 ? _sunView.GroundTransmittance(cosTheta) * _groundRadiance : Vector3.Zero;
        // Airglow brightens towards the horizon (a longer path through the emitting layer).
        var glow = cosTheta > 0 ? _glow * (1 + 2 * MathF.Pow(1 - cosTheta, 4)) : Vector3.Zero;
        var (sunSin, sunHorizontal) = (_sun.Y, MathF.Sqrt(MathF.Max(0, 1 - _sun.Y * _sun.Y)));
        var (moonSin, moonHorizontal) = (_moon.Y, MathF.Sqrt(MathF.Max(0, 1 - _moon.Y * _moon.Y)));
        var (sun, moon) = (_sunColumns, _moonColumns);
        var one = BitConverter.HalfToUInt16Bits((Half)1f);
        for (var x = from; x < to; x++)
        {
            var radiance = _sunView.Sample(sun.X0[x], sun.X1[x], sun.Fx[x], row0, row1, fy, sinTheta * sunHorizontal * sun.Cos[x] + cosTheta * sunSin)
                * _sunRadiance + ground + glow;
            if (_moonLit)
                radiance += _moonView.Sample(moon.X0[x], moon.X1[x], moon.Fx[x], row0, row1, fy, sinTheta * moonHorizontal * moon.Cos[x] + cosTheta * moonSin)
                    * _moonRadiance;
            var i = (y * width + x) * 3;
            rgb[i] = radiance.X;
            rgb[i + 1] = radiance.Y;
            rgb[i + 2] = radiance.Z;
            var h = (y * width + x) * 4;
            half[h] = Half16(radiance.X);
            half[h + 1] = Half16(radiance.Y);
            half[h + 2] = Half16(radiance.Z);
            half[h + 3] = one;
        }
    }

    // The bits of a half float (native byte order, as BitConverter.TryWriteBytes wrote them).
    private static ushort Half16(float value) => BitConverter.HalfToUInt16Bits((Half)Math.Min(value, 65000f));

    // EnvironmentMap.IrradianceSH9 of the map's box-filtered half (what EnvironmentUpload.Prepare uses), a run of one of its
    // rows at a time: rows 2y and 2y + 1 of the map are complete.
    private void AccumulateIrradiance(float[] rgb, int y, int from, int to)
    {
        var (width, w, h) = (_detail.MapWidth, _detail.MapWidth / 2, _detail.MapHeight / 2);
        Span<float> basis = stackalloc float[9];
        var theta = (y + .5) / h * Math.PI;
        var solidAngle = (float)(2 * Math.PI / w * Math.PI / h * Math.Sin(theta));
        var (sinTheta, cosTheta) = MathF.SinCos((float)theta);
        for (var x = from; x < to; x++)
        {
            EnvironmentMap.Basis(new Vector3(sinTheta * _shCos[x], cosTheta, sinTheta * _shSin[x]), basis);
            var (a, b) = ((2 * y * width + 2 * x) * 3, ((2 * y + 1) * width + 2 * x) * 3);
            var radiance = .25f * (new Vector3(rgb[a], rgb[a + 1], rgb[a + 2]) + new Vector3(rgb[a + 3], rgb[a + 4], rgb[a + 5])
                + new Vector3(rgb[b], rgb[b + 1], rgb[b + 2]) + new Vector3(rgb[b + 3], rgb[b + 4], rgb[b + 5]));
            for (var k = 0; k < 9; k++) _sh[k] += radiance * (basis[k] * solidAngle);
            _shWeight += solidAngle;
        }
    }
}
