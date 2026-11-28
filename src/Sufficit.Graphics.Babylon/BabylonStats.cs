namespace Sufficit.Graphics.Babylon;

/// <summary>Render statistics.</summary>
/// <param name="Meshes">Babylon meshes.</param>
/// <param name="Vertices">Total vertices.</param>
/// <param name="DrawCalls">Draw calls in the last frame.</param>
/// <param name="Fps">Frames per second.</param>
public sealed record BabylonStats(int Meshes, long Vertices, int DrawCalls, double Fps);
