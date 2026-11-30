namespace Sufficit.Graphics.WebGpu;

public sealed partial class WebGpuRenderer
{
    // Words per annotation in the placement buffer read by the executor: x, y, depth, visibility.
    internal const int AnnotationWords = 4;
    private double[] _annotationBuffer = [0];

    /// <summary>
    /// Projects <see cref="Scene.Annotations"/> for HTML overlays. <see cref="WebGpuView"/> renders the overlay and
    /// the executor asks for the placements once per drawn frame, only while the overlay has elements, so a scene
    /// without annotations costs nothing.
    /// </summary>
    public AnnotationLayout Annotations { get; } = new();

    /// <summary>
    /// Placements of the last frame's camera as the executor reads them: the count, then x and y (0..1 from the top
    /// left), depth and <see cref="AnnotationVisibility"/> per annotation. The buffer is reused between frames.
    /// </summary>
    internal ArraySegment<double> LayoutAnnotations()
    {
        if (Scene is not { Annotations.Count: > 0 } scene) return new ArraySegment<double>(_annotationBuffer, 0, 1);
        var placements = Annotations.Update(scene, Camera.View, Camera.Projection(_aspect));
        var words = 1 + placements.Length * AnnotationWords;
        if (_annotationBuffer.Length < words) _annotationBuffer = new double[Math.Max(words, _annotationBuffer.Length * 2)];
        var buffer = _annotationBuffer;
        buffer[0] = placements.Length;
        for (var i = 0; i < placements.Length; i++)
        {
            var (p, at) = (placements[i], 1 + i * AnnotationWords);
            (buffer[at], buffer[at + 1], buffer[at + 2], buffer[at + 3]) = (p.X, p.Y, p.Depth, (int)p.Visibility);
        }
        return new ArraySegment<double>(buffer, 0, words);
    }
}
