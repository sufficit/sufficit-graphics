namespace Sufficit.Graphics;

/// <summary>Where an annotation falls in the view in one frame.</summary>
/// <param name="X">Horizontal position, 0 at the left edge of the view and 1 at the right edge.</param>
/// <param name="Y">Vertical position, 0 at the top edge and 1 at the bottom edge.</param>
/// <param name="Depth">Distance from the camera along its view direction, in world units (for ordering).</param>
/// <param name="Visibility">Whether it is shown, and why not.</param>
public readonly record struct AnnotationPlacement(float X, float Y, float Depth, AnnotationVisibility Visibility)
{
    /// <summary>True when the annotation should be shown.</summary>
    public bool IsVisible => Visibility == AnnotationVisibility.Visible;
}
