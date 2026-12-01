namespace Sufficit.Graphics.WebGpu;

/// <summary>
/// The shadow passes of a frame (cascades, spot lights, point-light faces): those that ran and those whose map layer was
/// reused because nothing it shows changed since it was drawn (<see cref="SceneLighting.ShadowMapCaching"/>).
/// </summary>
/// <param name="Rendered">Shadow passes drawn this frame.</param>
/// <param name="Cached">Shadow passes whose layer was reused (not submitted).</param>
public readonly record struct ShadowPassCounts(int Rendered, int Cached)
{
    /// <summary>Every shadow pass of the frame, drawn or reused.</summary>
    public int Total => Rendered + Cached;

    /// <summary>For overlays and status lines, e.g. <c>4 drawn, 12 cached</c>.</summary>
    public override string ToString() => $"{Rendered} drawn, {Cached} cached";
}
