using System.Numerics;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// Sun, moon and star-field positions for <see cref="Sky"/>: a circular orbit on the ecliptic (obliquity 23.44°), local
/// solar time and latitude. Accurate to about a degree for the sun, which is what lighting needs (no equation of time, no
/// refraction). The moon sits on the ecliptic at <c>phase</c> × 360° east of the sun, so its lit side always faces the sun.
/// Scene frame: +Y up, north -Z, east +X, rotated by the north angle around +Y.
/// </summary>
internal static class CelestialPositions
{
    internal const float Obliquity = 23.44f * MathF.PI / 180;
    // Day of the March equinox (ecliptic longitude 0) and the length of the year.
    private const float EquinoxDay = 80, Year = 365.2422f;

    /// <summary>Direction towards the sun.</summary>
    internal static Vector3 Sun(float hours, float latitude, int day, float northAngle) =>
        Body(SunLongitude(day), hours, latitude, day, northAngle);

    /// <summary>Direction towards the moon at <paramref name="phase"/> (0 new, 0.5 full).</summary>
    internal static Vector3 Moon(float hours, float latitude, int day, float phase, float northAngle) =>
        Body(SunLongitude(day) + 2 * MathF.PI * phase, hours, latitude, day, northAngle);

    /// <summary>Ecliptic longitude of the sun on a circular orbit.</summary>
    internal static float SunLongitude(int day) => 2 * MathF.PI * (day - EquinoxDay) / Year;

    /// <summary>Right ascension and declination of a point of the ecliptic.</summary>
    internal static (float Ascension, float Declination) Equatorial(float longitude)
    {
        var (sin, cos) = MathF.SinCos(longitude);
        return (MathF.Atan2(MathF.Cos(Obliquity) * sin, cos), MathF.Asin(MathF.Sin(Obliquity) * sin));
    }

    /// <summary>
    /// Direction of a body on the ecliptic. The sun's hour angle is zero at 12 h; another body's is offset by the
    /// difference of right ascensions.
    /// </summary>
    internal static Vector3 Body(float longitude, float hours, float latitude, int day, float northAngle)
    {
        var (sunAscension, _) = Equatorial(SunLongitude(day));
        var (ascension, declination) = Equatorial(longitude);
        var hourAngle = (hours - 12) / 24 * 2 * MathF.PI + sunAscension - ascension;
        return Horizontal(hourAngle, declination, latitude, northAngle);
    }

    /// <summary>
    /// Local direction of an object at an hour angle and declination: east, north and up components, mapped to the scene
    /// (east +X, north -Z) and turned by the north angle.
    /// </summary>
    internal static Vector3 Horizontal(float hourAngle, float declination, float latitude, float northAngle)
    {
        var phi = latitude * MathF.PI / 180;
        var (sinH, cosH) = MathF.SinCos(hourAngle);
        var (sinD, cosD) = MathF.SinCos(declination);
        var (sinP, cosP) = MathF.SinCos(phi);
        var east = -cosD * sinH;
        var north = sinD * cosP - cosD * cosH * sinP;
        var up = sinD * sinP + cosD * cosH * cosP;
        return Scene(east, north, up, northAngle);
    }

    /// <summary>The celestial north pole: north, raised by the latitude.</summary>
    internal static Vector3 Pole(float latitude, float northAngle)
    {
        var (sin, cos) = MathF.SinCos(latitude * MathF.PI / 180);
        return Scene(0, cos, sin, northAngle);
    }

    /// <summary>
    /// Angle the star field has turned around the pole at a local solar time (sidereal: one turn per sidereal day, the
    /// sun's position on the ecliptic included), in radians.
    /// </summary>
    internal static float SiderealAngle(float hours, int day) =>
        ((hours - 12) / 24 * 2 * MathF.PI + Equatorial(SunLongitude(day)).Ascension) % (2 * MathF.PI);

    private static Vector3 Scene(float east, float north, float up, float northAngle)
    {
        var d = new Vector3(east, up, -north);
        if (northAngle == 0) return Vector3.Normalize(d);
        var (sin, cos) = MathF.SinCos(northAngle);
        return Vector3.Normalize(new Vector3(cos * d.X + sin * d.Z, d.Y, -sin * d.X + cos * d.Z));
    }
}
