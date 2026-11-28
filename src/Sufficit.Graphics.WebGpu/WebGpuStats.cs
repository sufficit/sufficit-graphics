namespace Sufficit.Graphics.WebGpu;

/// <summary>Renderer statistics.</summary>
/// <param name="Adapter">GPU adapter description.</param>
/// <param name="Draws">Draw calls in the last frame.</param>
/// <param name="Fps">Frames per second.</param>
/// <param name="FrameBytes">Size of the last frame packet sent from C#.</param>
public sealed record WebGpuStats(string Adapter, int Draws, double Fps, int FrameBytes);
