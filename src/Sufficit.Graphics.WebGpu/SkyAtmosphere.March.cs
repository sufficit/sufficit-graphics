using System.Numerics;

namespace Sufficit.Graphics.WebGpu;

internal sealed partial class SkyAtmosphere
{
    // Sky irradiance table: sine of the light's elevation from IrradianceLow to 1.
    private const int IrradianceEntries = 32, IrradianceElevations = 6, IrradianceAzimuths = 8, IrradianceSteps = 12;
    private const float IrradianceLow = -.35f;
    private Vector3[]? _irradiance;

    /// <summary>
    /// Integrates the light scattered towards a viewer at <see cref="ViewerAltitude"/> along <paramref name="direction"/>
    /// by a light in direction <paramref name="light"/>, per unit illuminance: Rayleigh single scattering with its phase plus
    /// every order of multiple scattering, single Mie scattering without its phase (the caller applies it), the
    /// transmittance at the end of the ray and whether that end is the ground.
    /// </summary>
    internal (Vector3 Rayleigh, Vector3 Mie, Vector3 Throughput, bool Ground) March(Vector3 direction, Vector3 light, int steps)
    {
        var r0 = BottomRadius + ViewerAltitude;
        var origin = new Vector3(0, r0, 0);
        var ground = DistanceToGround(r0, direction.Y);
        var length = ground >= 0 ? ground : DistanceToTop(r0, direction.Y);
        var rayleighPhase = SkyView.RayleighPhase(Vector3.Dot(direction, light));
        var (rayleigh, mie, throughput) = (Vector3.Zero, Vector3.Zero, Vector3.One);
        var previous = 0f;
        for (var s = 0; s < steps; s++)
        {
            // Quadratic steps: short near the viewer, where the density and its gradient are largest.
            var t = (s + 1f) / steps;
            var next = length * t * t;
            var dt = next - previous;
            var p = origin + direction * ((previous + next) * .5f);
            previous = next;
            var radius = p.Length();
            var muSun = Vector3.Dot(p, light) / radius;
            var medium = Medium(radius - BottomRadius);
            var step = Exp(-medium.Extinction * dt);
            var integral = throughput * Integral(step, medium.Extinction, dt);
            var toLight = ToLight(radius, muSun);
            var multiple = Multiple(radius, muSun) * (medium.Rayleigh + new Vector3(medium.Mie));
            rayleigh += (medium.Rayleigh * rayleighPhase * toLight + multiple) * integral;
            mie += toLight * medium.Mie * integral;
            throughput *= step;
        }
        return (rayleigh, mie, throughput, ground >= 0);
    }

    /// <summary>
    /// Irradiance of horizontal ground from the sky alone (the light's direct beam excluded) per unit illuminance of a
    /// light at elevation sine <paramref name="lightSine"/>. A table of 32 elevations, each a fixed quadrature of the upper
    /// hemisphere, built on first use: smooth in the elevation, which keeps the exposure adaptation smooth.
    /// </summary>
    internal Vector3 SkyIrradiance(float lightSine)
    {
        var table = _irradiance ??= BuildIrradiance();
        var x = (Math.Clamp(lightSine, IrradianceLow, 1) - IrradianceLow) / (1 - IrradianceLow) * (IrradianceEntries - 1);
        var i = Math.Min((int)x, IrradianceEntries - 2);
        return Vector3.Lerp(table[i], table[i + 1], x - i);
    }

    private Vector3[] BuildIrradiance()
    {
        var table = new Vector3[IrradianceEntries];
        var (dE, dA) = (MathF.PI / 2 / IrradianceElevations, MathF.PI / IrradianceAzimuths);
        for (var k = 0; k < IrradianceEntries; k++)
        {
            var sine = IrradianceLow + (1 - IrradianceLow) * k / (IrradianceEntries - 1);
            var light = new Vector3(MathF.Sqrt(1 - sine * sine), sine, 0);
            var sum = Vector3.Zero;
            for (var i = 0; i < IrradianceElevations; i++)
            {
                var (sinE, cosE) = MathF.SinCos((i + .5f) * dE);
                for (var j = 0; j < IrradianceAzimuths; j++)
                {
                    var (sinA, cosA) = MathF.SinCos((j + .5f) * dA);
                    var direction = new Vector3(cosE * cosA, sinE, cosE * sinA);
                    var (rayleigh, mie, _, _) = March(direction, light, IrradianceSteps);
                    // Both halves of the sky: it is symmetric about the light's vertical plane.
                    sum += (rayleigh + mie * SkyView.MiePhase(Vector3.Dot(direction, light))) * (2 * sinE * cosE * dE * dA);
                }
            }
            table[k] = sum;
        }
        return table;
    }
}
