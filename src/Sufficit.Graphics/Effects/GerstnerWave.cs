using System.Numerics;

namespace Sufficit.Graphics.Effects;

/// <summary>
/// One trochoidal (Gerstner) wave. Phase speed follows deep-water dispersion, ω = √(g·k), so long waves travel faster.
/// </summary>
/// <param name="Direction">Travel direction on the XZ plane (normalised on use).</param>
/// <param name="Wavelength">Crest-to-crest distance in metres.</param>
/// <param name="Amplitude">Height of the crest above the mean level in metres.</param>
/// <param name="Steepness">0 sine wave to 1 sharp crests (the sum over waves should stay at or below 1).</param>
public readonly record struct GerstnerWave(Vector2 Direction, float Wavelength, float Amplitude, float Steepness = .5f)
{
    /// <summary>Wave number 2π / L.</summary>
    public float K => 2 * MathF.PI / Math.Max(.01f, Wavelength);

    /// <summary>Angular frequency from deep-water dispersion (g = 9.8 m/s²).</summary>
    public float Omega => MathF.Sqrt(9.8f * K);
}
