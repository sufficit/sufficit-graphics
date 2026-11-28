using System.Numerics;

namespace Sufficit.Graphics.Effects;

/// <summary>Scene-wide weather and atmosphere read by renderers and physics.</summary>
public sealed class Weather
{
    /// <summary>Wind field.</summary>
    public Wind Wind { get; } = new();

    /// <summary>Rain intensity, 0 (dry) to 1 (downpour).</summary>
    public float Rain { get; set; }

    /// <summary>
    /// Surface wetness 0..1. Renderers darken porous albedo and smooth upward faces with it; <see cref="Advance"/>
    /// accumulates it while it rains and dries it afterwards.
    /// </summary>
    public float Wetness { get; set; }

    /// <summary>Fog extinction per metre at ground level (0 disables volumetric scattering).</summary>
    public float FogDensity { get; set; }

    /// <summary>Linear fog colour (in-scattered ambient).</summary>
    public Vector3 FogColor { get; set; } = new(.55f, .6f, .65f);

    /// <summary>Height over which fog density halves, in metres.</summary>
    public float FogHeightFalloff { get; set; } = 8;

    /// <summary>Henyey-Greenstein anisotropy of the scattering (0 isotropic, 0.6 strong forward glow around lights).</summary>
    public float Anisotropy { get; set; } = .55f;

    /// <summary>Time in seconds driving wind, waves and rain; advanced by <see cref="Advance"/>.</summary>
    public double Time { get; set; }

    /// <summary>Advances time and wetness (wets in about 2 minutes of heavy rain, dries in about 10).</summary>
    public void Advance(double seconds)
    {
        Time += seconds;
        var target = Rain > 0 ? Math.Min(1, Rain * 1.5f) : 0;
        var rate = Rain > 0 ? 1f / 120 : 1f / 600;
        Wetness = Wetness < target ? Math.Min(target, Wetness + rate * (float)seconds) : Math.Max(target, Wetness - rate * (float)seconds);
    }
}
