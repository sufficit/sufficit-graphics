namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// How finely the procedural sky (<see cref="SceneLighting.Sky"/>) is evaluated into its environment, decided once at
/// creation (<see cref="WebGpuViewOptions.SkyQuality"/>, <see cref="MobileQuality.SkyQuality"/>, reported by
/// <see cref="RenderQuality.SkyQuality"/>). Each level makes a generation cheaper in C# (the sky-view table and the map) and
/// on the GPU (the environment cube and its prefilter), which matters when the sun moves: the environment is generated and
/// prefiltered again every <see cref="Sky.EnvironmentUpdateAngle"/>. The discs, stars, key light and exposure are the same at
/// every level. Measured on a Mali-G72 (C33 in <c>docs/activities/202612020218-shadows-sun-readback-shapes.md</c>).
/// </summary>
public enum SkyQuality
{
    /// <summary>
    /// A 48 x 24 sky-view table of 16-step ray marches, a 256 x 128 map, a 128-texel cube with five specular mips prefiltered
    /// with 96 samples (scaled up with roughness).
    /// </summary>
    High = 0,
    /// <summary>
    /// A 40 x 16 table of 8-step marches (a quarter of the ray-march work), the same 256 x 128 map, a 64-texel cube with four
    /// specular mips (the roughest stays 8 x 8) prefiltered with 16 samples (about a twelfth of the prefilter samples): the horizon and the
    /// glow around a low sun come out slightly softer.
    /// </summary>
    Medium = 1,
    /// <summary>
    /// A 40 x 12 table of 6-step marches, a 128 x 64 map, a 32-texel cube with three specular mips prefiltered with 12 samples:
    /// a visibly softer horizon.
    /// </summary>
    Low = 2,
}
