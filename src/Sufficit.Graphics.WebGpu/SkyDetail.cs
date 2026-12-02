namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// The sizes a <see cref="SkyQuality"/> stands for: the sky-view table and its ray-march steps (<see cref="SkyView"/>), the
/// equirectangular map (<see cref="MapWidth"/> x <see cref="MapHeight"/>), the environment cube, its specular mips and the
/// prefilter's base sample count (<see cref="EnvironmentUpload"/>).
/// </summary>
internal readonly record struct SkyDetail(int TableRows, int TableColumns, int Steps, int MapWidth, int CubeSize, int SpecularLevels, int PrefilterSamples)
{
    /// <summary>What the sky used before quality levels (C27); the desktop default.</summary>
    internal static readonly SkyDetail High = new(48, 24, 16, 256, 128, EnvironmentUpload.SpecularMipLevels, EnvironmentUpload.PrefilterSamples);

    /// <summary>Map rows (half the width: 180 degrees of elevation).</summary>
    internal int MapHeight => MapWidth / 2;

    internal static SkyDetail Of(SkyQuality quality) => quality switch
    {
        SkyQuality.Medium => new(40, 16, 8, 256, 64, 4, 16),
        SkyQuality.Low => new(40, 12, 6, 128, 32, 3, 12),
        _ => High,
    };
}
