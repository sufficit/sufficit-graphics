namespace Sufficit.Graphics.WebGpu;

/// <summary>The effective resolution of a submitted frame, in physical pixels.</summary>
/// <param name="SceneWidth">Width of the scene's color target before upscaling.</param>
/// <param name="SceneHeight">Height of the scene's color target before upscaling.</param>
/// <param name="CanvasWidth">Width of the final output.</param>
/// <param name="CanvasHeight">Height of the final output.</param>
/// <param name="PixelRatio">Canvas backing pixels per CSS pixel, after the quality cap and dynamic scaling. One for a native pixel surface.</param>
/// <param name="Reason">Why this state was delivered.</param>
public readonly record struct RenderScaleChangedEventArgs(
    int SceneWidth, int SceneHeight, int CanvasWidth, int CanvasHeight, double PixelRatio, RenderScaleChangeReason Reason);
