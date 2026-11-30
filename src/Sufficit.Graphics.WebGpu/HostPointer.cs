namespace Sufficit.Graphics.WebGpu;

/// <summary>Pointer events a host forwards to a canvas without DOM events (see <see cref="WebGpuRenderer.PointerAsync"/>).</summary>
public enum HostPointer
{
    /// <summary>A button was pressed.</summary>
    Down,
    /// <summary>The pointer moved.</summary>
    Move,
    /// <summary>The button was released.</summary>
    Up,
    /// <summary>The gesture was cancelled.</summary>
    Cancel,
}
