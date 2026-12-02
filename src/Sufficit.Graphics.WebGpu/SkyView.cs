using System.Numerics;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Sky radiance seen from the ground for one light (the sun or the moon) at a given elevation, per unit of the light's
/// illuminance: Hillaire's sky-view table, by view elevation (finer near the horizon) and azimuth from the light (finer
/// near it; the sky is symmetric about the light's vertical plane). Rayleigh scattering (its phase included) and the
/// multiple scattering are stored together; single Mie scattering is stored without its sharp phase function, which
/// <see cref="Radiance"/> applies exactly per direction, so the halo around the sun stays round. Rows that reach the
/// ground also keep their transmittance, for the ground's own radiance. Buffers are reused between computations. The size
/// and the ray-march steps come from the <see cref="SkyQuality"/> (<see cref="SkyDetail"/>; 48 x 24 cells of 16 steps at
/// <see cref="SkyQuality.High"/>).
/// </summary>
internal sealed class SkyView
{
    private readonly Vector3[] _rayleigh, _mie, _ground;

    /// <summary>Elevation rows, azimuth columns and ray-march steps per cell.</summary>
    internal int Rows { get; }
    /// <inheritdoc cref="Rows"/>
    internal int Columns { get; }
    /// <inheritdoc cref="Rows"/>
    internal int Steps { get; }

    /// <summary>A table of <see cref="SkyQuality.High"/> size.</summary>
    internal SkyView() : this(SkyDetail.High) { }

    internal SkyView(SkyDetail detail)
    {
        (Rows, Columns, Steps) = (detail.TableRows, detail.TableColumns, detail.Steps);
        (_rayleigh, _mie, _ground) = (new Vector3[Rows * Columns], new Vector3[Rows * Columns], new Vector3[Rows]);
    }

    /// <summary>Sine of the light's elevation this table was computed for.</summary>
    internal float LightSine { get; private set; } = float.NaN;

    /// <summary>Integrates the sky for a light at elevation sine <paramref name="lightSine"/>.</summary>
    internal void Compute(SkyAtmosphere atmosphere, float lightSine)
    {
        Begin(lightSine);
        ComputeRows(atmosphere, 0, Rows);
    }

    /// <summary>Starts a computation for a light at elevation sine <paramref name="lightSine"/> (rows follow with <see cref="ComputeRows"/>).</summary>
    internal void Begin(float lightSine) => LightSine = Math.Clamp(lightSine, -1, 1);

    /// <summary>Integrates rows <paramref name="from"/> to <paramref name="to"/> (exclusive) for the light of <see cref="Begin"/>.</summary>
    internal void ComputeRows(SkyAtmosphere atmosphere, int from, int to)
    {
        for (var cell = from * Columns; cell < to * Columns; cell++) ComputeCell(atmosphere, cell);
    }

    /// <summary>Integrates one cell (row * <see cref="Columns"/> + column): the unit of work of a generation spread over frames.</summary>
    internal void ComputeCell(SkyAtmosphere atmosphere, int cell)
    {
        var (row, column) = (cell / Columns, cell % Columns);
        var light = new Vector3(MathF.Sqrt(1 - LightSine * LightSine), LightSine, 0);
        var (sinE, cosE) = MathF.SinCos(Elevation(row));
        var (sinA, cosA) = MathF.SinCos(Azimuth(column));
        var (rayleigh, mie, throughput, ground) = atmosphere.March(new Vector3(cosE * cosA, sinE, cosE * sinA), light, Steps);
        _rayleigh[cell] = rayleigh;
        _mie[cell] = mie;
        if (column == 0) _ground[row] = ground ? throughput : Vector3.Zero;
    }

    /// <summary>
    /// Radiance towards the viewer from direction <paramref name="view"/> per unit illuminance of a light in direction
    /// <paramref name="light"/> (whose elevation must match <see cref="LightSine"/>). Below the horizon it is the
    /// atmosphere in front of the ground; add <see cref="GroundTransmittance"/> times the ground's radiance.
    /// </summary>
    internal Vector3 Radiance(Vector3 view, Vector3 light) =>
        Sample(Column(RelativeAzimuth(view, light)), RowOf(view.Y), Vector3.Dot(view, light));

    /// <summary>
    /// Radiance at table coordinates (<see cref="Column"/>, <see cref="RowOf"/>) for a view at angle cosine
    /// <paramref name="cosToLight"/> from the light: what <see cref="Radiance"/> computes, for callers that walk a grid and
    /// reuse the coordinates of its rows and columns.
    /// </summary>
    internal Vector3 Sample(float column, float row, float cosToLight) =>
        Bilinear(_rayleigh, column, row) + Bilinear(_mie, column, row) * MiePhase(cosToLight);

    /// <summary>Transmittance from the viewer to the ground along a direction with this y (zero where it sees the sky).</summary>
    internal Vector3 GroundTransmittance(float viewY)
    {
        var y = Math.Clamp(RowOf(viewY), 0, Rows - 1);
        var (y0, y1) = ((int)y, Math.Min((int)y + 1, Rows - 1));
        return Vector3.Lerp(_ground[y0], _ground[y1], y - y0);
    }

    /// <summary>Elevation of a row: finer near the horizon (Hillaire's non-linear mapping).</summary>
    internal float Elevation(int row)
    {
        var c = row / (Rows - 1f) * 2 - 1;
        return MathF.Sign(c) * c * c * MathF.PI / 2;
    }

    /// <summary>Table row (fractional) of a view direction with this y.</summary>
    internal float RowOf(float viewY) => Row(MathF.Asin(Math.Clamp(viewY, -1, 1)));

    private float Row(float elevation)
    {
        var c = MathF.Sign(elevation) * MathF.Sqrt(MathF.Abs(elevation) / (MathF.PI / 2));
        return (c + 1) * .5f * (Rows - 1);
    }

    private float Azimuth(int column) => MathF.PI * Square(column / (Columns - 1f));

    /// <summary>Table column (fractional) of an azimuth from the light, 0 to π.</summary>
    internal float Column(float azimuth) => MathF.Sqrt(Math.Clamp(azimuth / MathF.PI, 0, 1)) * (Columns - 1);

    // Angle between the horizontal projections of the view and the light, 0 to π.
    private static float RelativeAzimuth(Vector3 view, Vector3 light)
    {
        var (a, b) = (new Vector2(view.X, view.Z), new Vector2(light.X, light.Z));
        var (la, lb) = (a.Length(), b.Length());
        if (la < 1e-6f || lb < 1e-6f) return 0;
        return MathF.Acos(Math.Clamp(Vector2.Dot(a, b) / (la * lb), -1, 1));
    }

    internal static float RayleighPhase(float cos) => 3 / (16 * MathF.PI) * (1 + cos * cos);

    // Cornette-Shanks, as in Hillaire 2020.
    internal static float MiePhase(float cos)
    {
        const float g = SkyAtmosphere.MieG, k = 3 / (8 * MathF.PI) * (1 - g * g) / (2 + g * g);
        var denominator = 1 + g * g - 2 * g * cos;
        return k * (1 + cos * cos) / (denominator * MathF.Sqrt(denominator));
    }

    private static float Square(float x) => x * x;

    /// <summary>The clamped integer cells and fraction of a table coordinate along rows or columns (as <see cref="Sample(float, float, float)"/> uses them).</summary>
    internal static (int Low, int High, float Fraction) Cell(float coordinate, int count)
    {
        coordinate = Math.Clamp(coordinate, 0, count - 1);
        var low = (int)coordinate;
        return (low, Math.Min(low + 1, count - 1), coordinate - low);
    }

    /// <summary>
    /// <see cref="Sample(float, float, float)"/> with the cells already found (<see cref="Cell"/>): columns <paramref name="x0"/> and
    /// <paramref name="x1"/>, rows starting at table offsets <paramref name="row0"/> and <paramref name="row1"/> (row times
    /// <see cref="Columns"/>). The same arithmetic, so the same result, for a grid walked row by row.
    /// </summary>
    internal Vector3 Sample(int x0, int x1, float fx, int row0, int row1, float fy, float cosToLight) =>
        Lerp(_rayleigh, x0, x1, fx, row0, row1, fy) + Lerp(_mie, x0, x1, fx, row0, row1, fy) * MiePhase(cosToLight);

    private static Vector3 Lerp(Vector3[] table, int x0, int x1, float fx, int row0, int row1, float fy)
    {
        var top = Vector3.Lerp(table[row0 + x0], table[row0 + x1], fx);
        var bottom = Vector3.Lerp(table[row1 + x0], table[row1 + x1], fx);
        return Vector3.Lerp(top, bottom, fy);
    }

    private Vector3 Bilinear(Vector3[] table, float x, float y)
    {
        x = Math.Clamp(x, 0, Columns - 1);
        y = Math.Clamp(y, 0, Rows - 1);
        var (x0, y0) = ((int)x, (int)y);
        var (x1, y1) = (Math.Min(x0 + 1, Columns - 1), Math.Min(y0 + 1, Rows - 1));
        var (fx, fy) = (x - x0, y - y0);
        var top = Vector3.Lerp(table[y0 * Columns + x0], table[y0 * Columns + x1], fx);
        var bottom = Vector3.Lerp(table[y1 * Columns + x0], table[y1 * Columns + x1], fx);
        return Vector3.Lerp(top, bottom, fy);
    }
}
