using System.Numerics;
using Sufficit.Graphics.Assets;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// What a <see cref="Sky"/> gives a frame, decided in C# once per frame without allocating: the sun and moon positions,
/// the key light (the sun through the atmosphere, the moon at night), the exposure adaptation, the words of the sky
/// globals and, when the sun or the moon moved far enough and the throttle allows it, a new environment map generated
/// from the model (<see cref="SkyEnvironment"/>), which the renderers upload as image-based lighting.
/// </summary>
internal sealed class SkyState
{
    // The key light switches from the sun to the moon at -3° of sun elevation, where the sun gives no direct light, and
    // the moon fades in until -9°; stars appear from the horizon to about -11.5°.
    private const float SunSetSine = .052f, NightSine = .156f, StarsSine = .2f;
    private static readonly Vector3 Luminance = new(.2126f, .7152f, .0722f);

    private readonly SkyEnvironment _generator = new();
    private Vector3 _environmentSun, _environmentMoon;
    private int _environmentSettings;
    private double _sinceGeneration = double.PositiveInfinity;

    /// <summary>Direction towards the sun.</summary>
    internal Vector3 Sun { get; private set; } = Vector3.UnitY;
    /// <summary>Direction towards the moon.</summary>
    internal Vector3 Moon { get; private set; } = -Vector3.UnitY;
    /// <summary>Direction the key light travels (towards the ground).</summary>
    internal Vector3 KeyDirection { get; private set; } = -Vector3.UnitY;
    /// <summary>Colour times intensity of the key light.</summary>
    internal Vector3 KeyRadiance { get; private set; }
    /// <summary>Multiplier of the exposure (1 without adaptation).</summary>
    internal float ExposureScale { get; private set; } = 1;
    /// <summary>0 by day, 1 once the sun is 9° below the horizon.</summary>
    internal float Night { get; private set; }
    /// <summary>The environment generated from the sky, or null before the first generation.</summary>
    internal EnvironmentMap? Environment { get; private set; }
    /// <summary>Environments generated so far (tests and telemetry).</summary>
    internal int Generations { get; private set; }
    /// <summary>A generation is under way (spread over frames).</summary>
    internal bool Advancing => _generator.Running;
    /// <summary>C# time of the last generation in milliseconds.</summary>
    internal double LastGenerationMs { get; private set; }
    /// <summary>C# time the sky took per frame (generation steps included), smoothed over about ten frames, in milliseconds.</summary>
    internal double FrameMs { get; private set; }

    private Vector3 _sunDisc, _moonDisc;
    private float _sunCos, _moonCos, _stars, _sidereal;
    private Vector3 _pole;
    private bool _drawn;

    /// <summary>
    /// Advances the sky by a frame of <paramref name="seconds"/>: positions, light and exposure every frame; a new
    /// environment when the throttle allows (always when <paramref name="exact"/>), at the sizes of
    /// <paramref name="quality"/> (a change generates again).
    /// </summary>
    internal void Advance(Sky sky, double seconds, bool exact, SkyQuality quality = SkyQuality.High)
    {
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        AdvanceTimed(sky, seconds, exact, SkyDetail.Of(quality));
        if (exact) return;
        var ms = (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        FrameMs = FrameMs * .9 + ms * .1;
    }

    private void AdvanceTimed(Sky sky, double seconds, bool exact, SkyDetail detail)
    {
        _sinceGeneration += Math.Max(0, seconds);
        Sun = sky.SunDirectionNow();
        Moon = sky.MoonDirectionNow();
        var atmosphere = SkyAtmosphere.For(sky.Haze, sky.GroundAlbedo);
        const float r0 = SkyAtmosphere.BottomRadius + SkyAtmosphere.ViewerAltitude;
        var sunLight = atmosphere.ToLight(r0, Sun.Y) * MathF.Max(0, sky.SunIlluminance);
        Night = SkyAtmosphere.SmoothStep(SunSetSine, NightSine, -Sun.Y);
        var moonIlluminance = MoonIlluminance(sky);
        var moonLight = atmosphere.ToLight(r0, Moon.Y) * moonIlluminance * sky.MoonColor;
        (KeyDirection, KeyRadiance) = Sun.Y > -SunSetSine ? (-Sun, sunLight) : (-Moon, moonLight * Night);
        ExposureScale = sky.AdaptExposure ? Adaptation(sky, atmosphere, sunLight, moonLight * Night, moonIlluminance) : 1;

        // Discs and stars for the output pass.
        var sunRadius = Math.Clamp(sky.SunDiscRadius, .01f, 10) * MathF.PI / 180;
        var moonRadius = Math.Clamp(sky.MoonDiscRadius, .01f, 10) * MathF.PI / 180;
        (_sunCos, _moonCos) = (MathF.Cos(sunRadius), MathF.Cos(moonRadius));
        _sunDisc = sunLight / SolidAngle(_sunCos);
        // The moon is a sphere lit from the sun's direction. Its disc is drawn at a readable brightness (1.5 times the moon's
        // illuminance at the centre of a full disc, through the atmosphere) rather than its physical radiance, which the
        // boosted moonlight would make a white blot at night and a glare by day.
        _moonDisc = atmosphere.ToLight(r0, Moon.Y) * (1.5f * MathF.Max(0, sky.MoonIlluminance)) * sky.MoonColor;
        _stars = MathF.Max(0, sky.Stars) * .04f * SkyAtmosphere.SmoothStep(0, StarsSine, -Sun.Y);
        _pole = CelestialPositions.Pole(sky.Latitude, sky.NorthAngle);
        _sidereal = CelestialPositions.SiderealAngle(sky.TimeOfDay, sky.DayOfYear);
        _drawn = sky.ShowBackground;

        // A generation under way continues within the frame's budget; an exact frame finishes it, then checks again.
        if (_generator.Running)
        {
            Continue(sky, exact);
            if (!exact) return;
        }
        var settings = Settings(sky);
        var resized = detail != _generator.Detail;
        if (Environment is not null && settings == _environmentSettings && !resized && !Moved(sky)) return;
        if (Environment is not null && !exact && !resized && _sinceGeneration < sky.EnvironmentUpdateInterval) return;
        _generator.Start(sky, atmosphere, Sun, Moon, sunLight, moonIlluminance * Night, detail);
        (_environmentSun, _environmentMoon, _environmentSettings, _sinceGeneration) = (Sun, Moon, settings, 0);
        // The first map of a sky (and of a new size) is made at once, so the first frame already shows it.
        Continue(sky, exact || Environment is null || resized);
    }

    private void Continue(Sky sky, bool all)
    {
        var budget = sky.GenerationBudget;
        var deadline = all || budget <= 0 ? long.MaxValue : System.Diagnostics.Stopwatch.GetTimestamp() + (long)(budget * System.Diagnostics.Stopwatch.Frequency / 1000);
        if (_generator.Step(deadline) is not { } map) return;
        (Environment, LastGenerationMs) = (map, _generator.LastMs);
        Generations++;
    }

    /// <summary>
    /// Illuminance of the moon above the atmosphere at its phase: a Lambertian sphere's phase law,
    /// (sin α + (π - α) cos α) / π with α the angle between the sun and the viewer seen from the moon.
    /// </summary>
    internal float MoonIlluminance(Sky sky)
    {
        var alpha = MathF.PI - MathF.Acos(Math.Clamp(Vector3.Dot(Sun, Moon), -1, 1));
        return MathF.Max(0, sky.MoonIlluminance) * MathF.Max(0, (MathF.Sin(alpha) + (MathF.PI - alpha) * MathF.Cos(alpha)) / MathF.PI);
    }

    // The sun and moon moved more than the update angle since the environment was generated (the moon only at night, the
    // sun until it is far below the horizon).
    private bool Moved(Sky sky)
    {
        var threshold = MathF.Cos(Math.Clamp(sky.EnvironmentUpdateAngle, 0, 90) * MathF.PI / 180);
        var sunMoved = Vector3.Dot(Sun, _environmentSun) < threshold && (Sun.Y > -.35f || _environmentSun.Y > -.35f);
        var moonMoved = Night > 0 && Vector3.Dot(Moon, _environmentMoon) < threshold;
        return sunMoved || moonMoved;
    }

    private static int Settings(Sky sky) => HashCode.Combine(HashCode.Combine(sky.Haze, sky.GroundAlbedo, sky.SunIlluminance, sky.MoonIlluminance),
        sky.MoonColor, sky.NightGlow);

    // (reference illuminance / ground illuminance)^0.6 between 1 and the cap: the reference is the ground under a sun 70°
    // high. Every term depends only on the sun and moon positions, so the exposure follows them smoothly.
    private float Adaptation(Sky sky, SkyAtmosphere atmosphere, Vector3 sunLight, Vector3 moonLight, float moonIlluminance)
    {
        const float r0 = SkyAtmosphere.BottomRadius + SkyAtmosphere.ViewerAltitude, referenceSine = .94f;
        var sun = MathF.Max(0, sky.SunIlluminance);
        var reference = sun * (Vector3.Dot(atmosphere.ToLight(r0, referenceSine), Luminance) * referenceSine
            + Vector3.Dot(atmosphere.SkyIrradiance(referenceSine), Luminance));
        var ground = Vector3.Dot(sunLight, Luminance) * MathF.Max(Sun.Y, 0) + Vector3.Dot(moonLight, Luminance) * MathF.Max(Moon.Y, 0)
            + sun * Vector3.Dot(atmosphere.SkyIrradiance(Sun.Y), Luminance)
            + moonIlluminance * Night * Vector3.Dot(atmosphere.SkyIrradiance(Moon.Y) * sky.MoonColor, Luminance)
            + MathF.PI * Vector3.Dot(sky.NightGlow, Luminance);
        if (reference <= 0 || ground <= 0) return 1;
        return Math.Clamp(MathF.Pow(reference / ground, .6f), 1, MathF.Max(1, sky.MaxExposureBoost));
    }

    private static float SolidAngle(float cos) => 2 * MathF.PI * MathF.Max(1 - cos, 1e-9f);

    /// <summary>Writes the sky words of the globals (<see cref="GlobalsLayout.Sky"/>); zero words draw no discs or stars.</summary>
    internal void Write(Span<float> sky)
    {
        Set(sky, 0, new Vector4(Sun, _sunCos));
        Set(sky, 4, new Vector4(Clamp(_sunDisc), _drawn ? 1 : 0));
        Set(sky, 8, new Vector4(Moon, _moonCos));
        Set(sky, 12, new Vector4(Clamp(_moonDisc), 0));
        Set(sky, 16, new Vector4(_stars, 0, 0, 0));
        Set(sky, 20, new Vector4(_pole, _sidereal));
    }

    // Half floats overflow at 65504; the disc is far above white at any exposure long before that.
    private static Vector3 Clamp(Vector3 v) => Vector3.Min(v, new Vector3(6e4f));

    private static void Set(Span<float> data, int offset, Vector4 v)
    {
        data[offset] = v.X;
        data[offset + 1] = v.Y;
        data[offset + 2] = v.Z;
        data[offset + 3] = v.W;
    }
}
