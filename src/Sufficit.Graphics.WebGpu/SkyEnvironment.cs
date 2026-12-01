using System.Diagnostics;
using System.Numerics;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Renders a <see cref="Sky"/> into an equirectangular environment map (256 x 128, projected to a 128-texel cube): the
/// sky lit by the sun, by the moon at night and by the night glow above the horizon; below it the atmosphere in front of
/// a Lambertian ground lit by the sun, the moon and the sky. The sun and moon discs and the stars are not in the map: the
/// output pass draws them sharp (they would blur in the cube, and the sun's beam is the directional light, so the
/// image-based lighting must not count it twice). The work is resumable: <see cref="Step"/> runs table and map rows until a
/// deadline, so a generation can be spread over several frames (<see cref="Sky.GenerationBudget"/>).
/// </summary>
internal sealed class SkyEnvironment
{
    internal const int Width = 256, Height = 128, CubeSize = 128;

    private readonly SkyView _sunView = new(), _moonView = new();
    private readonly float[] _sunColumn = new float[Width], _sunCos = new float[Width], _moonColumn = new float[Width], _moonCos = new float[Width];
    private SkyAtmosphere? _atmosphere;
    private Vector3 _sun, _moon, _sunRadiance, _moonRadiance, _groundRadiance, _glow;
    private bool _moonLit;
    private float[]? _rgb;
    // Half-float RGBA texels and the SH9 irradiance of the half-resolution map, built row by row (EnvironmentUpload.Remember).
    private byte[]? _half;
    private readonly Vector3[] _sh = new Vector3[9];
    private double _shWeight;
    // Work done: sun table cells, moon table cells, then map rows.
    private const int Cells = SkyView.Rows * SkyView.Columns;
    private int _sunCells, _moonCells, _mapRows;
    private long _ticks;

    /// <summary>A generation is under way.</summary>
    internal bool Running => _rgb is not null;

    /// <summary>C# time spent on the last finished generation, over all its steps, in milliseconds.</summary>
    internal double LastMs { get; private set; }

    /// <summary>
    /// Starts a map for the sun and moon directions. <paramref name="sunLight"/> is the sun's illuminance at the ground (through
    /// the atmosphere); <paramref name="moonIlluminance"/> the moon's above it, at its phase and night weight.
    /// </summary>
    internal void Start(Sky sky, SkyAtmosphere atmosphere, Vector3 sun, Vector3 moon, Vector3 sunLight, float moonIlluminance)
    {
        const float r0 = SkyAtmosphere.BottomRadius + SkyAtmosphere.ViewerAltitude;
        (_atmosphere, _sun, _moon) = (atmosphere, sun, moon);
        _moonLit = moonIlluminance > 0 && moon.Y > -.2f;
        _sunRadiance = new Vector3(MathF.Max(0, sky.SunIlluminance));
        _moonRadiance = sky.MoonColor * moonIlluminance;
        var groundIrradiance = sunLight * MathF.Max(sun.Y, 0) + _sunRadiance * atmosphere.SkyIrradiance(sun.Y) + MathF.PI * sky.NightGlow
            + _moonRadiance * (atmosphere.ToLight(r0, moon.Y) * MathF.Max(moon.Y, 0) + atmosphere.SkyIrradiance(moon.Y));
        _groundRadiance = atmosphere.Albedo / MathF.PI * groundIrradiance;
        _glow = sky.NightGlow;
        _sunView.Begin(sun.Y);
        if (_moonLit) _moonView.Begin(moon.Y);
        Columns(sun, _sunColumn, _sunCos);
        Columns(moon, _moonColumn, _moonCos);
        (_sunCells, _moonCells, _mapRows, _ticks) = (0, _moonLit ? 0 : Cells, 0, 0);
        _rgb = new float[Width * Height * 3];
        _half = new byte[Width * Height * 8];
        Array.Clear(_sh);
        _shWeight = 0;
    }

    /// <summary>
    /// Continues the generation until <paramref name="deadline"/> (a <see cref="Stopwatch"/> timestamp; at least one unit runs).
    /// Returns the map once it is complete, else null.
    /// </summary>
    internal EnvironmentMap? Step(long deadline)
    {
        if (_rgb is null || _atmosphere is null) return null;
        using var activity = WebGpuTelemetry.Source.StartActivity("graphics.sky.generate");
        var started = Stopwatch.GetTimestamp();
        do
        {
            // Units of a few hundred microseconds when interpreted: one table cell (a ray march), or one map row.
            if (_sunCells < Cells) _sunView.ComputeCell(_atmosphere, _sunCells++);
            else if (_moonCells < Cells) _moonView.ComputeCell(_atmosphere, _moonCells++);
            else MapRow(_mapRows++);
        }
        while (_mapRows < Height && Stopwatch.GetTimestamp() < deadline);
        _ticks += Stopwatch.GetTimestamp() - started;
        if (_mapRows < Height) return null;
        LastMs = _ticks * 1000.0 / Stopwatch.Frequency;
        var map = new EnvironmentMap(Width, Height, _rgb) { Name = "sky", CubeSize = CubeSize };
        EnvironmentUpload.Remember(map, _half!, Irradiance());
        (_rgb, _half) = (null, null);
        return map;
    }

    /// <summary>Drops a generation under way (the sky was turned off).</summary>
    internal void Cancel() => _rgb = null;

    private void MapRow(int y)
    {
        var rgb = _rgb!;
        var (sinTheta, cosTheta) = MathF.SinCos((y + .5f) / Height * MathF.PI);
        var row = SkyView.RowOf(cosTheta);
        var ground = cosTheta < 0 ? _sunView.GroundTransmittance(cosTheta) * _groundRadiance : Vector3.Zero;
        // Airglow brightens towards the horizon (a longer path through the emitting layer).
        var glow = cosTheta > 0 ? _glow * (1 + 2 * MathF.Pow(1 - cosTheta, 4)) : Vector3.Zero;
        var (sunSin, sunHorizontal) = (_sun.Y, MathF.Sqrt(MathF.Max(0, 1 - _sun.Y * _sun.Y)));
        var (moonSin, moonHorizontal) = (_moon.Y, MathF.Sqrt(MathF.Max(0, 1 - _moon.Y * _moon.Y)));
        for (var x = 0; x < Width; x++)
        {
            var radiance = _sunView.Sample(_sunColumn[x], row, sinTheta * sunHorizontal * _sunCos[x] + cosTheta * sunSin) * _sunRadiance + ground + glow;
            if (_moonLit) radiance += _moonView.Sample(_moonColumn[x], row, sinTheta * moonHorizontal * _moonCos[x] + cosTheta * moonSin) * _moonRadiance;
            var i = (y * Width + x) * 3;
            rgb[i] = radiance.X;
            rgb[i + 1] = radiance.Y;
            rgb[i + 2] = radiance.Z;
            var h = (y * Width + x) * 8;
            WriteHalf(h, radiance.X);
            WriteHalf(h + 2, radiance.Y);
            WriteHalf(h + 4, radiance.Z);
            WriteHalf(h + 6, 1);
        }
        if ((y & 1) == 1) AccumulateIrradiance(y / 2);
    }

    private void WriteHalf(int offset, float value) =>
        BitConverter.TryWriteBytes(_half.AsSpan(offset, 2), BitConverter.HalfToUInt16Bits((Half)Math.Min(value, 65000f)));

    // EnvironmentMap.IrradianceSH9 of the map's box-filtered half (what EnvironmentUpload.Prepare uses), one row of it at a
    // time: rows 2y and 2y + 1 are complete.
    private void AccumulateIrradiance(int y)
    {
        const int w = Width / 2, h = Height / 2;
        var rgb = _rgb!;
        Span<float> basis = stackalloc float[9];
        var theta = (y + .5) / h * Math.PI;
        var solidAngle = (float)(2 * Math.PI / w * Math.PI / h * Math.Sin(theta));
        var (sinTheta, cosTheta) = MathF.SinCos((float)theta);
        for (var x = 0; x < w; x++)
        {
            var phi = ((x + .5f) / w - .5f) * 2 * MathF.PI;
            EnvironmentMap.Basis(new Vector3(sinTheta * MathF.Cos(phi), cosTheta, sinTheta * MathF.Sin(phi)), basis);
            var (a, b) = ((2 * y * Width + 2 * x) * 3, ((2 * y + 1) * Width + 2 * x) * 3);
            var radiance = .25f * (new Vector3(rgb[a], rgb[a + 1], rgb[a + 2]) + new Vector3(rgb[a + 3], rgb[a + 4], rgb[a + 5])
                + new Vector3(rgb[b], rgb[b + 1], rgb[b + 2]) + new Vector3(rgb[b + 3], rgb[b + 4], rgb[b + 5]));
            for (var k = 0; k < 9; k++) _sh[k] += radiance * (basis[k] * solidAngle);
            _shWeight += solidAngle;
        }
    }

    // As IrradianceSH9: the quadrature normalised to 4π, the cosine-lobe convolution per band and the Lambertian 1/π.
    private Vector3[] Irradiance()
    {
        var norm = (float)(4 * Math.PI / _shWeight);
        ReadOnlySpan<float> band = [MathF.PI, 2 * MathF.PI / 3, 2 * MathF.PI / 3, 2 * MathF.PI / 3, MathF.PI / 4, MathF.PI / 4, MathF.PI / 4, MathF.PI / 4, MathF.PI / 4];
        var sh = new Vector3[9];
        for (var k = 0; k < 9; k++) sh[k] = _sh[k] * (norm * band[k] / MathF.PI);
        return sh;
    }

    // For each map column (azimuth φ, EnvironmentMap's convention u = atan2(z, x) / 2π + 0.5): the sky table's column for the
    // azimuth from the light, and the cosine of that azimuth difference. The map's columns are uniform in azimuth, so the
    // azimuth from a light is a difference and the angle to it follows from the row's elevation: no inverse trigonometry per
    // texel.
    private static void Columns(Vector3 light, float[] column, float[] cos)
    {
        var lightAzimuth = MathF.Atan2(light.Z, light.X);
        var overhead = light.X * light.X + light.Z * light.Z < 1e-12f;
        for (var x = 0; x < Width; x++)
        {
            var difference = MathF.Abs(((x + .5f) / Width - .5f) * 2 * MathF.PI - lightAzimuth);
            if (difference > MathF.PI) difference = 2 * MathF.PI - difference;
            if (overhead) difference = 0;
            column[x] = SkyView.Column(difference);
            cos[x] = MathF.Cos(difference);
        }
    }
}
