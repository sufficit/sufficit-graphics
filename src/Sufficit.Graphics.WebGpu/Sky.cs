using System.Numerics;

namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// A procedural, physically based sky (<see cref="SceneLighting.Sky"/>): an atmosphere of Rayleigh and Mie scattering
/// and ozone absorption over a planet (Hillaire 2020, single scattering plus his multiple-scattering approximation),
/// evaluated in C# for the sun and the moon. It replaces the environment map: the background shows the sky with sun and
/// moon discs and stars, the image-based lighting is generated from it (again when the sun or moon has moved
/// <see cref="EnvironmentUpdateAngle"/> degrees, at most once per <see cref="EnvironmentUpdateInterval"/>), and the
/// default directional light becomes the sun seen through the atmosphere (the moon at night). Set
/// <see cref="TimeOfDay"/>, <see cref="Latitude"/> and <see cref="DayOfYear"/>, or <see cref="SunDirection"/>; the
/// presets give common times. Fog, rain and the other weather keep working on top of it.
/// </summary>
/// <remarks>
/// Units are the scene's relative light units: <see cref="SunIlluminance"/> is the sun's illuminance above the
/// atmosphere, and the sky's radiance follows from it, so day, sunset and night keep their physical ratios.
/// <see cref="AdaptExposure"/> raises the exposure as the light fades, so a night stays readable. The model is evaluated
/// on the CPU into a small sky-view table and an equirectangular map (no per-pixel atmosphere on the GPU), so on a phone
/// the background costs one cube sample per pixel, as the environment background does.
/// </remarks>
public sealed class Sky
{
    /// <summary>Local solar time in hours (0 to 24; 12 is solar noon). Ignored when <see cref="SunDirection"/> is set.</summary>
    public float TimeOfDay { get; set; } = 12;
    /// <summary>Latitude in degrees (positive north).</summary>
    public float Latitude { get; set; } = 40;
    /// <summary>Day of the year (1 to 365; 80 is the March equinox, 172 the June solstice).</summary>
    public int DayOfYear { get; set; } = 172;
    /// <summary>
    /// Rotation of the compass around +Y, in radians. With 0, north is -Z and east +X (the sun rises towards +X and, in
    /// the northern hemisphere, culminates towards +Z).
    /// </summary>
    public float NorthAngle { get; set; }
    /// <summary>Direction towards the sun (not normalised), overriding the position from the time and place.</summary>
    public Vector3? SunDirection { get; set; }
    /// <summary>Lunar phase: 0 new moon, 0.25 first quarter, 0.5 full moon, 0.75 last quarter.</summary>
    public float MoonPhase { get; set; } = .5f;
    /// <summary>Direction towards the moon (not normalised), overriding the position from the phase.</summary>
    public Vector3? MoonDirection { get; set; }
    /// <summary>Haze: multiplier of the aerosol (Mie) density, 1 for a clear day, 3 to 5 for a hazy one (0 to 10).</summary>
    public float Haze { get; set; } = 1;
    /// <summary>Linear albedo of the ground below the horizon (also bounced into the sky's multiple scattering).</summary>
    public Vector3 GroundAlbedo { get; set; } = new(.3f, .28f, .25f);
    /// <summary>Illuminance of the sun above the atmosphere, in the scene's light units. Default 2.6: about the default sun at noon.</summary>
    public float SunIlluminance { get; set; } = 2.6f;
    /// <summary>
    /// Illuminance of the full moon above the atmosphere, in the same units. Default 0.05, far above the physical ratio
    /// (about 1/400,000 of the sun) so that <see cref="AdaptExposure"/> can make a moonlit night readable.
    /// </summary>
    public float MoonIlluminance { get; set; } = .05f;
    /// <summary>Linear tint of moonlight (night vision is bluer than daylight).</summary>
    public Vector3 MoonColor { get; set; } = new(.55f, .68f, 1);
    /// <summary>Linear radiance of the night sky without the moon (airglow and starlight), so a moonless night is not black.</summary>
    public Vector3 NightGlow { get; set; } = new(.0005f, .0007f, .0014f);
    /// <summary>Brightness of the stars (0 hides them). They fade in as the sun sets and turn with the sky.</summary>
    public float Stars { get; set; } = 1;
    /// <summary>Angular radius of the sun disc in degrees (the real sun is 0.27).</summary>
    public float SunDiscRadius { get; set; } = .27f;
    /// <summary>Angular radius of the moon disc in degrees (the real moon is 0.26; drawn larger by default).</summary>
    public float MoonDiscRadius { get; set; } = .5f;
    /// <summary>Show the sky as the background (otherwise <see cref="SceneLighting.Background"/> stays, and only the lighting follows the sky).</summary>
    public bool ShowBackground { get; set; } = true;
    /// <summary>
    /// Raise the exposure as the light on the ground fades (sunset, night): the exposure is multiplied by
    /// (noon illuminance / current illuminance)^0.6, from 1 up to <see cref="MaxExposureBoost"/>. The ratio depends only on
    /// the sky, so it changes smoothly with the sun.
    /// </summary>
    public bool AdaptExposure { get; set; } = true;
    /// <summary>Largest exposure multiplier of <see cref="AdaptExposure"/>. Default 16.</summary>
    public float MaxExposureBoost { get; set; } = 16;
    /// <summary>
    /// The image-based lighting and the background map are generated again when the sun or the moon moved this many
    /// degrees since the last generation (or a setting of the atmosphere changed). Default 1.
    /// </summary>
    public float EnvironmentUpdateAngle { get; set; } = 1;
    /// <summary>
    /// Least time between two generations in seconds of frame time (the CPU evaluates the model and the GPU prefilters the
    /// result). Default 0.5. Offscreen native renders (<c>NativeRenderer.Render</c>) are exact and ignore it.
    /// </summary>
    public float EnvironmentUpdateInterval { get; set; } = .5f;
    /// <summary>
    /// The most C# time a frame spends generating the environment, in milliseconds: a generation is spread over frames
    /// until it is done (the previous map stays meanwhile). Default 2. 0 generates in the frame that starts it; offscreen
    /// native renders and the first map of a sky are always made at once.
    /// </summary>
    public float GenerationBudget { get; set; } = 2;

    /// <summary>A clear summer noon (sun high in the south at 40° N).</summary>
    public static Sky Noon() => new() { TimeOfDay = 12 };

    /// <summary>A summer morning, the sun low in the east.</summary>
    public static Sky Morning() => new() { TimeOfDay = 7.5f };

    /// <summary>Just before sunset: a warm, low sun in the west and a red horizon.</summary>
    public static Sky Sunset() => new() { TimeOfDay = 19.1f };

    /// <summary>Civil twilight after sunset: the sun just below the horizon, a glowing west and the first stars.</summary>
    public static Sky Dusk() => new() { TimeOfDay = 19.9f };

    /// <summary>A clear night under a full moon, with stars.</summary>
    public static Sky Night() => new() { TimeOfDay = 23, MoonPhase = .5f };

    /// <summary>A preset by name (<c>noon</c>, <c>morning</c>, <c>sunset</c>, <c>dusk</c>, <c>night</c>), or null.</summary>
    public static Sky? Preset(string name) => name.ToLowerInvariant() switch
    {
        "noon" or "day" => Noon(),
        "morning" => Morning(),
        "sunset" => Sunset(),
        "dusk" or "twilight" => Dusk(),
        "night" => Night(),
        _ => null
    };

    /// <summary>
    /// Direction towards the sun for the current settings (<see cref="SunDirection"/> or the position from the time,
    /// latitude and day), normalised, +Y up.
    /// </summary>
    public Vector3 SunDirectionNow() => SunDirection is { } d && d != Vector3.Zero
        ? Vector3.Normalize(d) : CelestialPositions.Sun(TimeOfDay, Latitude, DayOfYear, NorthAngle);

    /// <summary>Direction towards the moon for the current settings, normalised.</summary>
    public Vector3 MoonDirectionNow() => MoonDirection is { } d && d != Vector3.Zero
        ? Vector3.Normalize(d) : CelestialPositions.Moon(TimeOfDay, Latitude, DayOfYear, MoonPhase, NorthAngle);
}
