namespace Sufficit.Graphics.WebGpu;

/// <summary>A click on the view and what it hit in the scene.</summary>
/// <param name="X">Horizontal position, 0 at the left edge of the canvas and 1 at the right edge.</param>
/// <param name="Y">Vertical position, 0 at the top edge and 1 at the bottom edge.</param>
/// <param name="Button">Pointer button (0 primary, 1 middle, 2 secondary).</param>
/// <param name="Hit">Closest surface under the pointer, or null when the click missed every mesh.</param>
public sealed record PointerPick(double X, double Y, int Button, RayHit? Hit);
