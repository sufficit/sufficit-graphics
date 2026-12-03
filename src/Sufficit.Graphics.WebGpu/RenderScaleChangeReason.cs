namespace Sufficit.Graphics.WebGpu;

/// <summary>What changed the effective pixel dimensions or density of a rendered frame.</summary>
public enum RenderScaleChangeReason
{
    /// <summary>The first applied state delivered to this subscriber.</summary>
    Initial,
    /// <summary>The host's drawing size or device pixel ratio changed. Takes precedence if resolution also adjusted.</summary>
    Resize,
    /// <summary>The renderer adjusted the scene or canvas resolution while the host size and density stayed the same.</summary>
    DynamicResolution
}
