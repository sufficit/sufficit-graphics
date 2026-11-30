namespace Sufficit.Graphics.WebGpu.Native;

/// <summary>A transcoded KTX2 texture: every mip level, either in one of the requested block formats or in RGBA8.</summary>
/// <param name="Width">Width of the base level in pixels.</param>
/// <param name="Height">Height of the base level in pixels.</param>
/// <param name="Target">Index of the requested target the levels use, or -1 for tightly packed RGBA8 rows.</param>
/// <param name="Levels">The mip levels, base level first; block formats are stored block row by block row.</param>
public sealed record Ktx2Image(int Width, int Height, int Target, IReadOnlyList<byte[]> Levels);
