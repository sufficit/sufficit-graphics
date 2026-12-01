using System.Numerics;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// The atmosphere of <see cref="Sky"/> (Hillaire, "A Scalable and Production Ready Sky and Atmosphere Rendering
/// Technique", 2020): Rayleigh and Mie scattering with exponential density, an ozone layer that only absorbs, over a planet
/// of 6360 km with a 100 km atmosphere, in kilometres. Two small tables are computed once per haze and ground albedo and
/// shared: the transmittance to the top of the atmosphere (Bruneton's parameterisation) and the multiple-scattering
/// transfer ψ_ms (isotropic, with the ground's bounce), which turns single scattering into a good approximation of all
/// orders. <see cref="SkyView"/> integrates the sky for one light direction with them.
/// </summary>
internal sealed partial class SkyAtmosphere
{
    internal const float BottomRadius = 6360, TopRadius = 6460, ViewerAltitude = .05f;
    private const float RayleighHeight = 8, MieHeight = 1.2f, MieScattering = 3.996e-3f, MieAbsorption = .444e-3f;
    internal const float MieG = .8f;
    private static readonly Vector3 RayleighScattering = new(5.802e-3f, 13.558e-3f, 33.1e-3f);
    private static readonly Vector3 OzoneAbsorption = new(.650e-3f, 1.881e-3f, .085e-3f);
    // Transmittance table: cos zenith (x) by altitude (y); multiple scattering: cos sun zenith (x) by altitude (y).
    internal const int TransmittanceWidth = 64, TransmittanceHeight = 32, MultipleSize = 16, MultipleDirections = 32;
    private const int TransmittanceSteps = 40, MultipleSteps = 12;

    // The most recently used atmospheres, newest first: renderers with different skies share them without rebuilding.
    private const int Cached = 4;
    private static readonly List<SkyAtmosphere> Recent = new(Cached);

    private readonly Vector3[] _transmittance = new Vector3[TransmittanceWidth * TransmittanceHeight];
    private readonly Vector3[] _multiple = new Vector3[MultipleSize * MultipleSize];

    private SkyAtmosphere(float haze, Vector3 albedo)
    {
        (Haze, Albedo) = (haze, albedo);
        BuildTransmittance();
        BuildMultipleScattering();
    }

    /// <summary>Aerosol density multiplier.</summary>
    internal float Haze { get; }
    /// <summary>Ground albedo.</summary>
    internal Vector3 Albedo { get; }

    /// <summary>The tables for a haze and ground albedo, built on first use (the last four are kept).</summary>
    internal static SkyAtmosphere For(float haze, Vector3 albedo)
    {
        haze = Math.Clamp(haze, 0, 10);
        albedo = Vector3.Clamp(albedo, Vector3.Zero, Vector3.One);
        lock (Recent)
        {
            for (var i = 0; i < Recent.Count; i++)
            {
                var atmosphere = Recent[i];
                if (atmosphere.Haze != haze || atmosphere.Albedo != albedo) continue;
                if (i > 0) { Recent.RemoveAt(i); Recent.Insert(0, atmosphere); }
                return atmosphere;
            }
            var built = new SkyAtmosphere(haze, albedo);
            if (Recent.Count == Cached) Recent.RemoveAt(Cached - 1);
            Recent.Insert(0, built);
            return built;
        }
    }

    /// <summary>Scattering coefficients (Rayleigh, Mie) and extinction per kilometre at an altitude.</summary>
    internal (Vector3 Rayleigh, float Mie, Vector3 Extinction) Medium(float altitude)
    {
        var h = MathF.Max(altitude, 0);
        var rayleigh = RayleighScattering * MathF.Exp(-h / RayleighHeight);
        var mieDensity = Haze * MathF.Exp(-h / MieHeight);
        var ozone = MathF.Max(0, 1 - MathF.Abs(h - 25) / 15);
        return (rayleigh, MieScattering * mieDensity, rayleigh + new Vector3((MieScattering + MieAbsorption) * mieDensity) + OzoneAbsorption * ozone);
    }

    /// <summary>Distance from radius <paramref name="r"/> along cos zenith <paramref name="mu"/> to the top of the atmosphere.</summary>
    internal static float DistanceToTop(float r, float mu) =>
        MathF.Max(0, -r * mu + MathF.Sqrt(MathF.Max(0, r * r * (mu * mu - 1) + TopRadius * TopRadius)));

    /// <summary>Distance to the ground, or a negative value when the ray misses it.</summary>
    internal static float DistanceToGround(float r, float mu)
    {
        var discriminant = r * r * (mu * mu - 1) + BottomRadius * BottomRadius;
        return mu < 0 && discriminant >= 0 ? -r * mu - MathF.Sqrt(discriminant) : -1;
    }

    /// <summary>Cos zenith of the horizon seen from radius <paramref name="r"/> (negative above the ground).</summary>
    internal static float HorizonMu(float r)
    {
        var sin = MathF.Min(1, BottomRadius / r);
        return -MathF.Sqrt(MathF.Max(0, 1 - sin * sin));
    }

    /// <summary>
    /// Transmittance from radius <paramref name="r"/> to the top of the atmosphere along <paramref name="mu"/>, or towards
    /// a light: rays that hit the planet are in its shadow. The shadow edge is smoothed over the sun's angular size.
    /// </summary>
    internal Vector3 ToLight(float r, float mu)
    {
        var horizon = HorizonMu(r);
        var visible = SmoothStep(-.005f, .005f, mu - horizon);
        return visible <= 0 ? Vector3.Zero : Transmittance(r, MathF.Max(mu, horizon)) * visible;
    }

    /// <summary>Transmittance to the top of the atmosphere from the table (the ray must not hit the planet).</summary>
    internal Vector3 Transmittance(float r, float mu)
    {
        var (x, y) = TransmittanceCoordinates(r, mu);
        return Bilinear(_transmittance, TransmittanceWidth, TransmittanceHeight, x, y);
    }

    /// <summary>ψ_ms: light scattered once more by every order of multiple scattering, per unit scattering coefficient.</summary>
    internal Vector3 Multiple(float r, float muSun)
    {
        var x = (muSun * .5f + .5f) * (MultipleSize - 1);
        var y = Math.Clamp((r - BottomRadius) / (TopRadius - BottomRadius), 0, 1) * (MultipleSize - 1);
        return Bilinear(_multiple, MultipleSize, MultipleSize, x, y);
    }

    // Bruneton 2017: x from the distance to the top between its least and largest values, y from the distance to the
    // horizon. Both in texels.
    private static (float X, float Y) TransmittanceCoordinates(float r, float mu)
    {
        var h = MathF.Sqrt(TopRadius * TopRadius - BottomRadius * BottomRadius);
        var rho = MathF.Sqrt(MathF.Max(0, r * r - BottomRadius * BottomRadius));
        var d = DistanceToTop(r, mu);
        var (dMin, dMax) = (TopRadius - r, rho + h);
        var xMu = dMax > dMin ? (d - dMin) / (dMax - dMin) : 0;
        return (Math.Clamp(xMu, 0, 1) * (TransmittanceWidth - 1), Math.Clamp(rho / h, 0, 1) * (TransmittanceHeight - 1));
    }

    private void BuildTransmittance()
    {
        var h = MathF.Sqrt(TopRadius * TopRadius - BottomRadius * BottomRadius);
        for (var j = 0; j < TransmittanceHeight; j++)
        {
            var rho = h * j / (TransmittanceHeight - 1);
            var r = MathF.Sqrt(rho * rho + BottomRadius * BottomRadius);
            for (var i = 0; i < TransmittanceWidth; i++)
            {
                var (dMin, dMax) = (TopRadius - r, rho + h);
                var d = dMin + (float)i / (TransmittanceWidth - 1) * (dMax - dMin);
                var mu = d == 0 ? 1 : Math.Clamp((h * h - rho * rho - d * d) / (2 * r * d), -1, 1);
                _transmittance[j * TransmittanceWidth + i] = Exp(-OpticalDepth(r, mu, d));
            }
        }
    }

    private Vector3 OpticalDepth(float r, float mu, float length)
    {
        var dt = length / TransmittanceSteps;
        var depth = Vector3.Zero;
        for (var s = 0; s < TransmittanceSteps; s++)
        {
            var t = (s + .5f) * dt;
            depth += Medium(RadiusAt(r, mu, t) - BottomRadius).Extinction * dt;
        }
        return depth;
    }

    /// <summary>Radius after travelling <paramref name="t"/> from radius <paramref name="r"/> at cos zenith <paramref name="mu"/>.</summary>
    internal static float RadiusAt(float r, float mu, float t) => MathF.Sqrt(t * t + 2 * r * mu * t + r * r);

    // Hillaire 2020, section 5.5: from each point, integrate second-order scattering of an isotropic phase over the sphere
    // (with the ground's Lambertian bounce) and the transfer f_ms; all orders sum to L2 / (1 - f_ms).
    private void BuildMultipleScattering()
    {
        for (var j = 0; j < MultipleSize; j++)
        {
            var r = BottomRadius + (TopRadius - BottomRadius) * Math.Clamp(j / (MultipleSize - 1f), 1e-4f, 1 - 1e-4f);
            for (var i = 0; i < MultipleSize; i++)
            {
                var muSun = i / (MultipleSize - 1f) * 2 - 1;
                var sun = new Vector3(MathF.Sqrt(MathF.Max(0, 1 - muSun * muSun)), muSun, 0);
                var (second, transfer) = (Vector3.Zero, Vector3.Zero);
                for (var k = 0; k < MultipleDirections; k++)
                {
                    var direction = Fibonacci(k, MultipleDirections);
                    var (l, f) = MarchIsotropic(r, direction, sun);
                    second += l;
                    transfer += f;
                }
                second /= MultipleDirections;
                transfer /= MultipleDirections;
                _multiple[j * MultipleSize + i] = second / (Vector3.One - Vector3.Min(transfer, new Vector3(.999f)));
            }
        }
    }

    // One direction of the multiple-scattering integral: single scattering of the light with an isotropic phase, the
    // scattering itself (f_ms), and the ground's bounce where the ray ends on it.
    private (Vector3 Light, Vector3 Transfer) MarchIsotropic(float r, Vector3 direction, Vector3 sun)
    {
        const float isotropic = 1 / (4 * MathF.PI);
        var mu = direction.Y;
        var ground = DistanceToGround(r, mu);
        var length = ground >= 0 ? ground : DistanceToTop(r, mu);
        var (light, transfer, throughput) = (Vector3.Zero, Vector3.Zero, Vector3.One);
        var origin = new Vector3(0, r, 0);
        var dt = length / MultipleSteps;
        for (var s = 0; s < MultipleSteps; s++)
        {
            var p = origin + direction * ((s + .5f) * dt);
            var radius = p.Length();
            var medium = Medium(radius - BottomRadius);
            var scattering = medium.Rayleigh + new Vector3(medium.Mie);
            var step = Exp(-medium.Extinction * dt);
            var integral = Integral(step, medium.Extinction, dt);
            light += throughput * scattering * isotropic * ToLight(radius, Vector3.Dot(p, sun) / radius) * integral;
            transfer += throughput * scattering * integral;
            throughput *= step;
        }
        if (ground >= 0)
        {
            var p = origin + direction * ground;
            var normal = Vector3.Normalize(p);
            var cos = Vector3.Dot(normal, sun);
            light += throughput * ToLight(BottomRadius, cos) * MathF.Max(cos, 0) * Albedo / MathF.PI;
        }
        return (light, transfer);
    }

    /// <summary>∫₀^dt T(t) dt over a homogeneous step: (1 - e^(-σ dt)) / σ per channel.</summary>
    internal static Vector3 Integral(Vector3 step, Vector3 extinction, float dt) => new(
        extinction.X > 1e-7f ? (1 - step.X) / extinction.X : dt,
        extinction.Y > 1e-7f ? (1 - step.Y) / extinction.Y : dt,
        extinction.Z > 1e-7f ? (1 - step.Z) / extinction.Z : dt);

    internal static Vector3 Exp(Vector3 v) => new(MathF.Exp(v.X), MathF.Exp(v.Y), MathF.Exp(v.Z));

    internal static float SmoothStep(float edge0, float edge1, float x)
    {
        var t = Math.Clamp((x - edge0) / (edge1 - edge0), 0, 1);
        return t * t * (3 - 2 * t);
    }

    // Uniform directions on the sphere (spherical Fibonacci).
    private static Vector3 Fibonacci(int i, int n)
    {
        var y = 1 - (i + .5f) / n * 2;
        var radius = MathF.Sqrt(MathF.Max(0, 1 - y * y));
        var (sin, cos) = MathF.SinCos(i * 2.39996323f);
        return new Vector3(cos * radius, y, sin * radius);
    }

    private static Vector3 Bilinear(Vector3[] table, int width, int height, float x, float y)
    {
        x = Math.Clamp(x, 0, width - 1);
        y = Math.Clamp(y, 0, height - 1);
        var (x0, y0) = ((int)x, (int)y);
        var (x1, y1) = (Math.Min(x0 + 1, width - 1), Math.Min(y0 + 1, height - 1));
        var (fx, fy) = (x - x0, y - y0);
        var top = Vector3.Lerp(table[y0 * width + x0], table[y0 * width + x1], fx);
        var bottom = Vector3.Lerp(table[y1 * width + x0], table[y1 * width + x1], fx);
        return Vector3.Lerp(top, bottom, fy);
    }
}
