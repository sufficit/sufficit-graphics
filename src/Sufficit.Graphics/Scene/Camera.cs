namespace Sufficit.Graphics;

/// <summary>Camera looking down local -Z with +Y up.</summary>
public sealed class Camera
{
    /// <summary>Optional name.</summary>
    public string? Name { get; set; }
    /// <summary>Projection.</summary>
    public CameraProjection Projection { get; set; }
    /// <summary>Vertical field of view in radians.</summary>
    public float YFov { get; set; } = .8f;
    /// <summary>Aspect ratio; null uses the viewport.</summary>
    public float? AspectRatio { get; set; }
    /// <summary>Near plane.</summary>
    public float ZNear { get; set; } = .01f;
    /// <summary>Far plane; null means infinite (perspective only).</summary>
    public float? ZFar { get; set; } = 1000;
    /// <summary>Orthographic half width.</summary>
    public float XMag { get; set; } = 1;
    /// <summary>Orthographic half height.</summary>
    public float YMag { get; set; } = 1;
}
