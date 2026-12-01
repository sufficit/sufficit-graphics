namespace Sufficit.Graphics.WebGpu;

/// <summary>What a shadow pass does with its map layer this frame (<see cref="ShadowCache.Resolve"/>).</summary>
internal enum ShadowLayerState
{
    /// <summary>The pass runs and the layer remembers it.</summary>
    Draw,
    /// <summary>The layer already holds exactly this pass: nothing is drawn.</summary>
    Same,
    /// <summary>
    /// The layer holds an older pass and is not due yet (a far cascade redrawn every few frames, C32): nothing is drawn and
    /// the frame uses the projection the layer was drawn with.
    /// </summary>
    Stale,
}
