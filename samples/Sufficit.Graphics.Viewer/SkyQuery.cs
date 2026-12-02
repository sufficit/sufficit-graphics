using System.Globalization;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Viewer;

/// <summary>
/// The procedural sky options of the viewer's query and the CLI (C27): <c>sky=noon|morning|sunset|dusk|night|&lt;hours&gt;</c>
/// (<c>sky=1</c> is noon), <c>lat=</c> degrees, <c>day=</c> of the year, <c>haze=</c>, <c>moonphase=</c> (0.5 full),
/// <c>stars=</c>, <c>adapt=0</c> (no exposure adaptation), <c>skybg=0</c> (keep the background colour) and the update
/// policy (C33) <c>skyangle=</c> degrees, <c>skyinterval=</c> seconds and <c>skybudget=</c> milliseconds. The viewer also
/// reads <c>daycycle=&lt;seconds per day&gt;</c> to run the clock.
/// </summary>
public static class SkyQuery
{
    /// <summary>The sky the options ask for, or null without <c>sky=</c> (or with <c>sky=0</c>).</summary>
    public static Sky? Parse(Func<string, string?> value)
    {
        if (value("sky") is not { Length: > 0 } text || text == "0") return null;
        float? Number(string key) => float.TryParse(value(key), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : null;
        var sky = Sky.Preset(text) ?? (text != "1" && float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var hours)
            ? new Sky { TimeOfDay = hours } : Sky.Noon());
        if (Number("lat") is { } latitude) sky.Latitude = latitude;
        if (Number("day") is { } day) sky.DayOfYear = (int)day;
        if (Number("haze") is { } haze) sky.Haze = haze;
        if (Number("moonphase") is { } phase) sky.MoonPhase = phase;
        if (Number("stars") is { } stars) sky.Stars = stars;
        if (value("adapt") == "0") sky.AdaptExposure = false;
        if (value("skybg") == "0") sky.ShowBackground = false;
        if (Number("skyangle") is { } angle) sky.EnvironmentUpdateAngle = angle;
        if (Number("skyinterval") is { } interval) sky.EnvironmentUpdateInterval = interval;
        if (Number("skybudget") is { } budget) sky.GenerationBudget = budget;
        return sky;
    }
}
