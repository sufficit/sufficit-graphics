using System.Diagnostics;
using System.Numerics;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Renders a <see cref="Sky"/> into an equirectangular environment map (256 x 128 at <see cref="SkyQuality.High"/>, projected
/// to a 128-texel cube; smaller at lower qualities, <see cref="SkyDetail"/>): the sky lit by the sun, by the moon at night and
/// by the night glow above the horizon; below it the atmosphere in front of a Lambertian ground lit by the sun, the moon and
/// the sky. The sun and moon discs and the stars are not in the map: the output pass draws them sharp (they would blur in
/// the cube, and the sun's beam is the directional light, so the image-based lighting must not count it twice). The work is
/// resumable: <see cref="Step"/> runs table and map rows until a deadline, so a generation can be spread over several frames
/// (<see cref="Sky.GenerationBudget"/>). Maps, their texels and their uploads come from a pool of <see cref="PoolSize"/>, so a
/// moving sun allocates nothing once the pool is full.
/// </summary>
internal sealed partial class SkyEnvironment
{
    /// <summary>Map size and cube size at <see cref="SkyQuality.High"/>.</summary>
    internal const int Width = 256, Height = 128, CubeSize = 128;
    // Three maps in turn: the renderer compares maps by reference, and an exact frame can finish two generations at once, so a
    // map is written again only after two newer ones (whose uploads copy the texels when they are made).
    internal const int PoolSize = 3;

    private SkyDetail _detail;
    private SkyView _sunView = null!, _moonView = null!;
    private Columns _sunColumns = null!, _moonColumns = null!;
    // Per column of the half-resolution map: cos φ and sin φ of the SH9 projection.
    private float[] _shCos = null!, _shSin = null!;
    private readonly Slot[] _pool = new Slot[PoolSize];
    private int _next;
    private SkyAtmosphere? _atmosphere;
    private Vector3 _sun, _moon, _sunRadiance, _moonRadiance, _groundRadiance, _glow;
    private bool _moonLit;
    // The map being written: its linear texels, its half-float RGBA texels and the SH9 irradiance of its half-resolution
    // copy, built row by row (EnvironmentUpload.Remember).
    private Slot? _current;
    private readonly Vector3[] _sh = new Vector3[9];
    private double _shWeight;
    // Work done: sun table cells, moon table cells, then map units (runs of texels, SH9 runs).
    private int _cells, _sunCells, _moonCells, _mapUnits;
    private long _ticks;

    internal SkyEnvironment() : this(SkyDetail.High) { }

    internal SkyEnvironment(SkyDetail detail) => Resize(detail);

    /// <summary>The sizes in use.</summary>
    internal SkyDetail Detail => _detail;

    /// <summary>A generation is under way.</summary>
    internal bool Running => _current is not null;

    /// <summary>C# time spent on the last finished generation, over all its steps, in milliseconds.</summary>
    internal double LastMs { get; private set; }

    /// <summary>
    /// Starts a map for the sun and moon directions. <paramref name="sunLight"/> is the sun's illuminance at the ground (through
    /// the atmosphere); <paramref name="moonIlluminance"/> the moon's above it, at its phase and night weight.
    /// <paramref name="detail"/> sets the sizes (a change drops the pool).
    /// </summary>
    internal void Start(Sky sky, SkyAtmosphere atmosphere, Vector3 sun, Vector3 moon, Vector3 sunLight, float moonIlluminance, SkyDetail detail)
    {
        if (detail != _detail) Resize(detail);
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
        _sunColumns.Set(sun, _sunView);
        _moonColumns.Set(moon, _moonView);
        (_sunCells, _moonCells, _mapUnits, _ticks) = (0, _moonLit ? 0 : _cells, 0, 0);
        _current = _pool[_next] ??= new Slot(_detail);
        _next = (_next + 1) % PoolSize;
        Array.Clear(_sh);
        _shWeight = 0;
    }

    private void Resize(SkyDetail detail)
    {
        _detail = detail;
        (_sunView, _moonView) = (new SkyView(detail), new SkyView(detail));
        _cells = detail.TableRows * detail.TableColumns;
        (_sunColumns, _moonColumns) = (new Columns(detail.MapWidth), new Columns(detail.MapWidth));
        var w = detail.MapWidth / 2;
        (_shCos, _shSin) = (new float[w], new float[w]);
        for (var x = 0; x < w; x++)
        {
            var phi = ((x + .5f) / w - .5f) * 2 * MathF.PI;
            (_shCos[x], _shSin[x]) = (MathF.Cos(phi), MathF.Sin(phi));
        }
        Array.Clear(_pool);
        (_next, _current) = (0, null);
    }

    /// <summary>
    /// Continues the generation until <paramref name="deadline"/> (a <see cref="Stopwatch"/> timestamp; at least one unit runs).
    /// Returns the map once it is complete, else null.
    /// </summary>
    internal EnvironmentMap? Step(long deadline)
    {
        if (_current is not { } slot || _atmosphere is null) return null;
        var units = MapUnits;
        using var activity = WebGpuTelemetry.Source.StartActivity("graphics.sky.generate");
        var started = Stopwatch.GetTimestamp();
        do
        {
            // Units of a few hundred microseconds when interpreted: one table cell (a ray march), or a run of map texels.
            if (_sunCells < _cells) _sunView.ComputeCell(_atmosphere, _sunCells++);
            else if (_moonCells < _cells) _moonView.ComputeCell(_atmosphere, _moonCells++);
            else MapUnit(slot, _mapUnits++);
        }
        while (_mapUnits < units && Stopwatch.GetTimestamp() < deadline);
        _ticks += Stopwatch.GetTimestamp() - started;
        if (_mapUnits < units) return null;
        LastMs = _ticks * 1000.0 / Stopwatch.Frequency;
        Irradiance(slot.Irradiance);
        _current = null;
        return slot.Map;
    }

    /// <summary>Drops a generation under way (the sky was turned off).</summary>
    internal void Cancel() => _current = null;

    // As IrradianceSH9: the quadrature normalised to 4π, the cosine-lobe convolution per band and the Lambertian 1/π.
    private static readonly float[] Bands = [MathF.PI, 2 * MathF.PI / 3, 2 * MathF.PI / 3, 2 * MathF.PI / 3, MathF.PI / 4, MathF.PI / 4, MathF.PI / 4, MathF.PI / 4, MathF.PI / 4];

    private void Irradiance(Vector3[] sh)
    {
        var norm = (float)(4 * Math.PI / _shWeight);
        var band = Bands;
        for (var k = 0; k < 9; k++) sh[k] = _sh[k] * (norm * band[k] / MathF.PI);
    }
}
