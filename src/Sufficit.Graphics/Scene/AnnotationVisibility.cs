namespace Sufficit.Graphics;

/// <summary>Why an annotation is shown or hidden in a frame (<see cref="AnnotationPlacement.Visibility"/>).</summary>
public enum AnnotationVisibility
{
    /// <summary>On screen, facing the camera and not occluded.</summary>
    Visible,
    /// <summary>Outside the view, behind the camera or hidden by <see cref="Annotation.Visible"/>.</summary>
    Offscreen,
    /// <summary>Its normal points away from the camera (the anchor is on the far side of the model).</summary>
    FacingAway,
    /// <summary>Scene geometry lies between the camera and the anchor.</summary>
    Occluded
}
