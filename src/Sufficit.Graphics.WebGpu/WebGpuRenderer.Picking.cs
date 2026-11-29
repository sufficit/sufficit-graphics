namespace Sufficit.Graphics.WebGpu;

public sealed partial class WebGpuRenderer
{
    private float _aspect = 1;

    /// <summary>
    /// Raised when the user clicks the canvas (a press released without dragging). The ray is cast in C# against
    /// <see cref="Scene"/> only while someone is subscribed.
    /// </summary>
    public event Action<PointerPick>? Picked;

    /// <summary>
    /// Closest surface of <see cref="Scene"/> under a canvas position, or null. Helper geometry added by the renderer
    /// (the ground) is not part of the scene and is never returned.
    /// </summary>
    /// <param name="x">0 at the left edge of the canvas, 1 at the right edge.</param>
    /// <param name="y">0 at the top edge, 1 at the bottom edge.</param>
    public RayHit? Pick(double x, double y) => Scene?.Raycast(Camera.ScreenRay((float)x, (float)y, _aspect), Camera.Far);

    private void Click(double x, double y, int button)
    {
        if (Picked is { } handler) handler(new PointerPick(x, y, button, Pick(x, y)));
    }
}
