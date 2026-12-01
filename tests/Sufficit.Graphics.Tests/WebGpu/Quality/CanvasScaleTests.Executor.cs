using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Tests;

public partial class CanvasScaleTests
{
    // A stand-in executor: applies the last request at its floor (a fraction of the full ratio) before the next frame, as
    // resize() does, and costs fixedMs + sceneMs * (scene pixels) + outputMs * (canvas pixels), relative to the full canvas.
    private sealed class Executor(RenderScale scale, float floor, double fixedMs, double sceneMs, double outputMs)
    {
        internal float Applied { get; private set; } = 1;
        internal int Resizes { get; private set; }
        internal (int Width, int Height) Render { get; private set; }

        internal void Frames(int count)
        {
            for (var i = 0; i < count; i++)
            {
                var applied = Math.Min(1, Math.Max(scale.CanvasRequest, floor));
                if (applied != Applied) (Applied, Resizes) = (applied, Resizes + 1);
                var (w, h) = ((int)MathF.Round(800 * Applied), (int)MathF.Round(1200 * Applied));
                var s = scale.Scale;
                Render = scale.Next((fixedMs + sceneMs * s * s + outputMs * Applied * Applied) / 1000, w, h, Applied);
            }
        }

        internal void Cost(double scene) => sceneMs = scene;
    }
}
