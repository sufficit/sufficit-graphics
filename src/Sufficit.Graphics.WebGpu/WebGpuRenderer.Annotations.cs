namespace Sufficit.Graphics.WebGpu;

public sealed partial class WebGpuRenderer
{
    private readonly AnnotationBuffer _annotationBuffer = new();

    /// <summary>
    /// Projects <see cref="Scene.Annotations"/> for HTML overlays. <see cref="WebGpuView"/> renders the overlay and
    /// the executor asks for the placements once per drawn frame, only while the overlay has elements, so a scene
    /// without annotations costs nothing. A renderer in a worker posts them to the page instead
    /// (<see cref="SendAnnotations"/>).
    /// </summary>
    public AnnotationLayout Annotations { get; } = new();

    /// <summary>Placements of the last frame's camera as the executor reads them (<see cref="AnnotationBuffer"/>).</summary>
    internal ArraySegment<double> LayoutAnnotations() =>
        _annotationBuffer.Layout(Annotations, Scene, Camera.View, Camera.Projection(_aspect));

    /// <summary>The names of <see cref="Scene.Annotations"/> as a JSON array (<see cref="AnnotationBuffer.Names"/>).</summary>
    internal string AnnotationNames() => AnnotationBuffer.Names(Scene);
}
