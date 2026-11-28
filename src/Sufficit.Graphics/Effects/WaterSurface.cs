using System.Numerics;

namespace Sufficit.Graphics.Effects;

/// <summary>
/// Animated water plane (lake, sea or puddle). Renderers draw Gerstner waves, a planar mirror reflection, refraction with
/// depth absorption and foam; <see cref="Displacement"/> lets gameplay and physics sample the same surface on the CPU.
/// </summary>
public sealed class WaterSurface
{
    /// <summary>Optional name.</summary>
    public string? Name { get; set; }
    /// <summary>Centre of the plane; Y is the mean water level.</summary>
    public Vector3 Center { get; set; }
    /// <summary>Extent on X and Z in metres.</summary>
    public Vector2 Size { get; set; } = new(40, 40);
    /// <summary>Grid cells per side (wave detail).</summary>
    public int Resolution { get; set; } = 128;
    /// <summary>Linear colour of thin water.</summary>
    public Vector3 ShallowColor { get; set; } = new(.10f, .42f, .40f);
    /// <summary>Linear colour of deep water.</summary>
    public Vector3 DeepColor { get; set; } = new(.01f, .07f, .10f);
    /// <summary>Visibility depth in metres: light is absorbed over about this distance.</summary>
    public float Clarity { get; set; } = 3;
    /// <summary>Scale of the reflection (1 physically based Fresnel, 0 none).</summary>
    public float Reflectivity { get; set; } = 1;
    /// <summary>Render a planar mirror reflection of the scene (otherwise only the environment is reflected).</summary>
    public bool Mirror { get; set; } = true;
    /// <summary>Crest height, relative to the summed amplitudes, where foam starts (0..1).</summary>
    public float FoamThreshold { get; set; } = .65f;
    /// <summary>Waves; at most four are drawn.</summary>
    public List<GerstnerWave> Waves { get; } =
    [
        new(new Vector2(1, .2f), 8, .12f, .55f),
        new(new Vector2(.6f, 1), 4.3f, .06f, .45f),
        new(new Vector2(-.4f, .9f), 2.1f, .03f, .35f),
    ];

    /// <summary>Calm, mirror-like water (a pond on a still day).</summary>
    public static WaterSurface Calm(Vector3 center, Vector2 size)
    {
        var water = new WaterSurface { Center = center, Size = size, Clarity = 5 };
        water.Waves.Clear();
        water.Waves.Add(new GerstnerWave(new Vector2(1, .3f), 3, .01f, .2f));
        water.Waves.Add(new GerstnerWave(new Vector2(-.5f, 1), 1.3f, .006f, .2f));
        return water;
    }

    /// <summary>World-space displacement of the point that rests at (x, z) on the mean surface.</summary>
    public Vector3 Displacement(float x, float z, double time)
    {
        var offset = Vector3.Zero;
        var n = Math.Max(1, Math.Min(4, Waves.Count));
        foreach (var wave in Waves.Take(4))
        {
            var d = Vector2.Normalize(wave.Direction);
            var k = wave.K;
            var q = wave.Steepness / (k * Math.Max(1e-4f, wave.Amplitude) * n);
            var phase = k * Vector2.Dot(d, new Vector2(x, z)) - wave.Omega * (float)time;
            var (sin, cos) = MathF.SinCos(phase);
            offset += new Vector3(q * wave.Amplitude * d.X * cos, wave.Amplitude * sin, q * wave.Amplitude * d.Y * cos);
        }
        return offset;
    }

    /// <summary>Approximate surface height at (x, z) (ignores the small horizontal displacement).</summary>
    public float Height(float x, float z, double time) => Center.Y + Displacement(x, z, time).Y;
}
